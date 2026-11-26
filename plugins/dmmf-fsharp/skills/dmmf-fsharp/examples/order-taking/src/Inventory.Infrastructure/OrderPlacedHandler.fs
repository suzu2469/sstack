/// 注文コンテキストの OrderPlaced イベントを受けて在庫を引き当てる（ルール15）。
/// 読み込み → 純粋なワークフロー → 書き込み（在庫の減算・アウトボックス・処理済みの記録を1つのトランザクションで）。
module Inventory.Infrastructure.OrderPlacedHandler

open Messaging
open Ordering.Contracts
open Inventory.Contracts
open Inventory.Domain.Common
open Inventory.Domain.ReserveStock

// 腐敗防止層: 注文の公開契約 → 在庫の言葉のコマンド
let private toCommand (orderPlaced: OrderPlacedDto) : ReserveStockCommand =
    { ReserveStockCommand.OrderId = orderPlaced.OrderId
      Lines =
        orderPlaced.Lines
        |> Array.toList
        |> List.map (fun line ->
            { UnvalidatedReservationLine.ProductCode = line.ProductCode
              Quantity = line.Quantity }) }

let private toChanges (reserveEvent: ReserveStockEvent) : InventoryChange list =
    match reserveEvent with
    | StockReserved(order, lines) ->
        [ for line in lines do
              DecreaseStock(StockProductCode.value line.ProductCode, StockQuantity.value line.Quantity)
          AddToOutbox(box { StockReservedDto.OrderId = OrderReference.value order }) ]
    | StockReservationFailed(order, shortProducts) ->
        [ AddToOutbox(
              box
                  { StockReservationFailedDto.OrderId = OrderReference.value order
                    ShortProductCodes = shortProducts |> List.map StockProductCode.value }
          ) ]

let create (database: InventoryDatabase) (reserveStock: ReserveStockWorkflow) : MessageHandler =
    MessageHandler.forEvent<OrderPlacedDto> (fun messageId orderPlaced ->
        async {
            // 同じメッセージが2回届いても、2回引き当てない（冪等）
            if not (database.IsProcessed messageId) then
                match reserveStock (toCommand orderPlaced) with
                | Ok reserveEvent -> database.Commit(MarkProcessed messageId :: toChanges reserveEvent)
                | Error error ->
                    // 注文側で検証済みのデータなので、ここに来るのはプログラミングエラー。
                    // 本番ではデッドレターに送って調査する
                    failwith $"引き当てできない注文データです: {orderPlaced.OrderId} %A{error}"
        })
