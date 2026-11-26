/// Validate → 製品ごとに必要な数量を合計 → 足りない製品があれば失敗、なければ引き当て
module Inventory.Domain.ReserveStock.Implementation

open FsToolkit.ErrorHandling
open SharedKernel
open Inventory.Domain.Common

let private toReservationLine (line: UnvalidatedReservationLine) : Result<ReservationLine, ValidationError> =
    result {
        let! code = StockProductCode.create "ProductCode" line.ProductCode
        let! quantity = StockQuantity.create "Quantity" line.Quantity
        return { ReservationLine.ProductCode = code; Quantity = quantity }
    }

// 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
let private decide (getAvailableStock: GetAvailableStock) order (lines: ReservationLine list) : ReserveStockEvent =
    let shortProducts =
        lines
        |> List.groupBy (fun line -> line.ProductCode)
        |> List.filter (fun (code, group) ->
            let required = group |> List.map (fun line -> line.Quantity) |> StockQuantity.sum
            getAvailableStock code |> StockQuantity.isShortOf required)
        |> List.map fst

    if List.isEmpty shortProducts then
        StockReserved(order, lines)
    else
        StockReservationFailed(order, shortProducts)

let reserveStock (getAvailableStock: GetAvailableStock) : ReserveStockWorkflow =
    fun command ->
        result {
            let! order = OrderReference.create "OrderId" command.OrderId
            let! lines = command.Lines |> List.traverseResultM toReservationLine
            return decide getAvailableStock order lines
        }
