/// 注文コンテキストの OrderPlaced イベントを受けて、在庫を引き当てるワークフローを呼ぶ（ルール15）。
/// ここでするのは、腐敗防止層での変換・トランザクションの開始・重複配信の除外・ワークフローの呼び出しだけ。
module Inventory.Infrastructure.OrderPlacedHandler

open Messaging
open Ordering.Contracts
open Inventory.Domain.ReserveStock

// 腐敗防止層（ルール12）: 注文の公開契約 → 在庫の言葉のコマンド
let private toCommand (orderPlaced: OrderPlacedDto) : ReserveStockCommand =
    { ReserveStockCommand.OrderId = orderPlaced.OrderId
      Lines =
        orderPlaced.Lines
        |> Array.toList
        |> List.map (fun line ->
            { UnvalidatedReservationLine.ProductCode = line.ProductCode
              Quantity = line.Quantity }) }

/// トランザクションごとに、そのトランザクションを使う依存を渡してワークフローを組み立てる関数
type ReserveStockIn = InventoryTransaction -> ReserveStockWorkflow

let create (database: InventoryDatabase) (reserveStockIn: ReserveStockIn) (log: string -> unit) : MessageHandler =
    MessageHandler.forEvent<OrderPlacedDto> (fun messageId orderPlaced ->
        async {
            do!
                database.Transaction(fun tx ->
                    Inbox.receiveOnce tx.Inbox messageId (fun () ->
                        async {
                            match! reserveStockIn tx (toCommand orderPlaced) with
                            | Ok _ -> ()
                            | Error error ->
                                // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す
                                //（本番ではデッドレターに送って調査する）。例外だけがトランザクションごと取り消され、もう一度配信される。
                                log $"引き当てできない注文データです: {orderPlaced.OrderId} %A{error}"
                        }))

            // 処理済みの記録があるので、もう一度届いた OrderPlaced（確認メールの送り直しなど）は捨てる。送り直しを頼むことはない
            return HandlerOutcome.Handled
        })
