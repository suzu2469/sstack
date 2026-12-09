/// 在庫コンテキストのイベントを受けて、ワークフローを呼ぶ（ルール15）。
/// ここでするのは、腐敗防止層での変換・トランザクションの開始・重複配信の除外・ワークフローの呼び出しだけ。
/// 確定するか取り消すかの判断も、保存も、ワークフローが行う。
module Ordering.Infrastructure.StockReservationHandlers

open System
open Messaging
open Inventory.Contracts
open Ordering.Domain.ApplyStockReservation

/// トランザクションごとに、そのトランザクションを使う依存を渡してワークフローを組み立てる関数
type ApplyStockReservationIn = OrderingTransaction -> ApplyStockReservationWorkflow

let private receive
    (database: OrderingDatabase)
    (applyStockReservationIn: ApplyStockReservationIn)
    (log: string -> unit)
    (messageId: Guid)
    (outcome: StockReservationOutcome)
    : Async<HandlerOutcome> =
    async {
        do!
            database.Transaction(fun tx ->
                Inbox.receiveOnce tx.Inbox messageId (fun () ->
                    async {
                        match! applyStockReservationIn tx outcome with
                        | Ok _ -> ()
                        | Error error ->
                            // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。
                            // 例外（インフラの障害）だけがトランザクションごと取り消され、もう一度配信される。
                            log $"在庫の引き当て結果を反映しませんでした: %A{error}"
                    }))

        // 処理済みの記録があるので、もう一度届いても捨てる。送り直しを頼むことはない
        return HandlerOutcome.Handled
    }

let create
    (database: OrderingDatabase)
    (applyStockReservationIn: ApplyStockReservationIn)
    (log: string -> unit)
    : MessageHandler list =
    [
      // 在庫が引き当てられた → 注文を確定する
      MessageHandler.forEvent<StockReservedDto> (fun messageId reserved ->
          receive database applyStockReservationIn log messageId (InventoryAdapter.fromReserved reserved))
      // 在庫が足りなかった → 注文を取り消す
      MessageHandler.forEvent<StockReservationFailedDto> (fun messageId failed ->
          receive database applyStockReservationIn log messageId (InventoryAdapter.fromFailed failed)) ]
