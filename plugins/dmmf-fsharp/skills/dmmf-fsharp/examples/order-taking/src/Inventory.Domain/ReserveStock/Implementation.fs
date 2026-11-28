/// Validate → 今の在庫を読み込む → 製品ごとに必要な数量を合計して判断（純粋関数）→ 保存
module Inventory.Domain.ReserveStock.Implementation

open FsToolkit.ErrorHandling
open SharedKernel
open Inventory.Domain.Common

// 注意: ReservationLine と StockLevel は同じフィールド名を持つので、レコードを作るときは型名で修飾する。

let private toReservationLine (line: UnvalidatedReservationLine) : Result<ReservationLine, ValidationError> =
    result {
        let! code = StockProductCode.create "ProductCode" line.ProductCode
        let! quantity = StockQuantity.create "Quantity" line.Quantity
        return { ReservationLine.ProductCode = code; Quantity = quantity }
    }

/// 製品ごとに、必要な数量を合計する
let private requiredByProduct (lines: ReservationLine list) : StockLevel list =
    lines
    |> List.groupBy (fun (line: ReservationLine) -> line.ProductCode)
    |> List.map (fun (code, group) ->
        { StockLevel.ProductCode = code
          Quantity = group |> List.map (fun (line: ReservationLine) -> line.Quantity) |> StockQuantity.sum })

// 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
let private decide
    order
    (lines: ReservationLine list)
    (required: StockLevel list)
    (available: StockLevel list)
    : StockLevel list * ReserveStockEvent =
    let availableOf code : StockQuantity =
        (available |> List.find (fun (level: StockLevel) -> level.ProductCode = code)).Quantity

    let shortProducts =
        required
        |> List.filter (fun need -> availableOf need.ProductCode |> StockQuantity.isShortOf need.Quantity)
        |> List.map (fun need -> need.ProductCode)

    if List.isEmpty shortProducts then
        let remaining =
            required
            |> List.map (fun need ->
                { StockLevel.ProductCode = need.ProductCode
                  Quantity = availableOf need.ProductCode |> StockQuantity.remainingAfter need.Quantity })

        remaining, StockReserved(order, lines)
    else
        [], StockReservationFailed(order, shortProducts)

let reserveStock (getAvailableStock: GetAvailableStock) (saveStockReservation: SaveStockReservation) : ReserveStockWorkflow =
    fun command ->
        asyncResult {
            let! order = OrderReference.create "OrderId" command.OrderId
            let! lines = command.Lines |> List.traverseResultM toReservationLine

            let required = requiredByProduct lines

            let! available =
                required
                |> List.map (fun need ->
                    async {
                        let! quantity = getAvailableStock need.ProductCode
                        return { StockLevel.ProductCode = need.ProductCode; Quantity = quantity }
                    })
                |> Async.Sequential
                |> Async.map (Array.toList >> Ok)

            let stock, reserveEvent = decide order lines required available
            do! saveStockReservation stock reserveEvent |> Async.map Ok
            return reserveEvent
        }
