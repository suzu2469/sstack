/// Validate → 製品ごとに必要な数量を合計する → 今の在庫を読み込む → 判断（純粋関数）→ 保存
module Inventory.Domain.ReserveStock.Implementation

open FsToolkit.ErrorHandling
open SharedKernel
open Inventory.Domain.Common

// 注意: ReservationLine・StockLevel・RequiredStock は同じフィールド名を持つので、レコードを作るときは型名で修飾する。

/// 製品ごとに合計した、引き当てに必要な数量（ワークフローの途中でだけ使う）
type private RequiredStock =
    { ProductCode: StockProductCode
      Quantity: RequiredQuantity }

// ---------------------------------------------------------------
// ステップ1: コマンドを検証する（注文 ID → 明細が1つ以上あるか → 明細ごとの製品コードと数量）
// ---------------------------------------------------------------

let private toReservationLine (line: UnvalidatedReservationLine) : Result<ReservationLine, ValidationError> =
    result {
        let! code = StockProductCode.create "ProductCode" line.ProductCode
        let! quantity = ReservationQuantity.create "Quantity" line.Quantity
        return { ReservationLine.ProductCode = code; Quantity = quantity }
    }

// 明細が1つもないコマンドは検証エラー（引き当てるものがないのに、引き当てたことにしない）。
// 1つ以上あれば、ここで NonEmptyList にする（StockReserved の明細も1つ以上になる）
let private ensureLines
    (lines: UnvalidatedReservationLine list)
    : Result<NonEmptyList<UnvalidatedReservationLine>, ValidationError> =
    lines
    |> NonEmptyList.ofList
    |> Result.requireSome { FieldName = "Lines"; Message = "引き当てる明細を1つ以上指定してください" }

let private validateCommand
    (command: ReserveStockCommand)
    : Result<OrderReference * NonEmptyList<ReservationLine>, ValidationError> =
    result {
        let! order = OrderReference.create "OrderId" command.OrderId
        let! unvalidatedLines = ensureLines command.Lines
        let! lines = unvalidatedLines |> NonEmptyList.traverseResultM toReservationLine
        return order, lines
    }

// ---------------------------------------------------------------
// ステップ2: 製品ごとに、必要な数量を合計する
// ---------------------------------------------------------------

let private requiredByProduct (lines: NonEmptyList<ReservationLine>) : RequiredStock list =
    NonEmptyList.toList lines
    |> List.groupBy (fun (line: ReservationLine) -> line.ProductCode)
    |> List.map (fun (code, group) ->
        { RequiredStock.ProductCode = code
          Quantity = group |> List.map (fun (line: ReservationLine) -> line.Quantity) |> RequiredQuantity.total })

// ---------------------------------------------------------------
// ステップ4: 判断する（純粋関数）
// 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
// ---------------------------------------------------------------

let private decide
    order
    (lines: NonEmptyList<ReservationLine>)
    (required: RequiredStock list)
    (available: StockLevel list)
    : StockLevel list * ReserveStockEvent =
    let availableOf code : StockQuantity =
        (available |> List.find (fun (level: StockLevel) -> level.ProductCode = code)).Quantity

    let shortProducts =
        required
        |> List.filter (fun (need: RequiredStock) -> availableOf need.ProductCode |> StockQuantity.isShortOf need.Quantity)
        |> List.map (fun (need: RequiredStock) -> need.ProductCode)

    if List.isEmpty shortProducts then
        let remaining =
            required
            |> List.map (fun (need: RequiredStock) ->
                { StockLevel.ProductCode = need.ProductCode
                  Quantity = availableOf need.ProductCode |> StockQuantity.remainingAfter need.Quantity })

        remaining, StockReserved(order, lines)
    else
        [], StockReservationFailed(order, shortProducts)

// ---------------------------------------------------------------
// ワークフロー全体: 読み込み → 判断 → 保存
// ---------------------------------------------------------------

let reserveStock (getAvailableStock: GetAvailableStock) (saveStockReservation: SaveStockReservation) : ReserveStockWorkflow =
    fun command ->
        asyncResult {
            let! order, lines = validateCommand command

            let required = requiredByProduct lines

            // ステップ3: 製品ごとに、今の在庫数を読み込む
            let! available =
                required
                |> List.map (fun (need: RequiredStock) ->
                    async {
                        let! quantity = getAvailableStock need.ProductCode
                        return { StockLevel.ProductCode = need.ProductCode; Quantity = quantity }
                    })
                |> Async.Sequential
                |> Async.map (Array.toList >> Ok)

            let stock, reserveEvent = decide order lines required available

            // ステップ5: 引き当て後の在庫数とイベントを保存する（足りなかったときはイベントだけ）
            do! saveStockReservation stock reserveEvent |> Async.map Ok
            return reserveEvent
        }
