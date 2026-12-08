/// ワークフローの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
/// 何をいつ保存するか（引き当てるか、在庫をいくつにするか）はワークフローが決める。
/// どちらも、呼び出し側が始めたトランザクションの中で使う。
module Inventory.Infrastructure.StockStorage

open Inventory.Contracts
open Inventory.Domain.Common
open Inventory.Domain.ReserveStock

// ルール8: ドメインイベント → 公開契約（Contracts）
let private toContract (reserveEvent: ReserveStockEvent) : obj =
    match reserveEvent with
    | StockReserved(order, _) -> box { StockReservedDto.OrderId = OrderReference.value order }
    | StockReservationFailed(order, shortProducts) ->
        box
            { StockReservationFailedDto.OrderId = OrderReference.value order
              ShortProductCodes = shortProducts |> List.map StockProductCode.value }

let getAvailableStock (tx: InventoryTransaction) : GetAvailableStock =
    fun productCode ->
        async {
            // 保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー（例外でよい）
            match StockQuantity.create "Stock" (tx.AvailableOf(StockProductCode.value productCode)) with
            | Ok quantity -> return quantity
            | Error error -> return failwith $"保存されている在庫数が不正です: %A{error}"
        }

let saveStockReservation (tx: InventoryTransaction) : SaveStockReservation =
    fun stock reserveEvent ->
        async {
            for level in stock do
                tx.SetStock (StockProductCode.value level.ProductCode) (StockQuantity.value level.Quantity)

            tx.AddToOutbox(toContract reserveEvent)
        }
