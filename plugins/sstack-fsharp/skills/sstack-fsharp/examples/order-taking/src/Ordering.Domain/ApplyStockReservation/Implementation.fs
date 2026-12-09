/// 読み込み → 判断（純粋関数）→ 保存
module Ordering.Domain.ApplyStockReservation.Implementation

open FsToolkit.ErrorHandling
open Ordering.Domain.Common

// 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
let private resolve
    (currentState: OrderState)
    (outcome: StockReservationOutcome)
    : Result<OrderState * ApplyStockReservationEvent, ApplyStockReservationError> =
    match currentState, outcome with
    | PendingStock order, StockWasReserved _ -> Ok(Confirmed order, OrderConfirmed order)
    | PendingStock order, StockWasShort(_, shortProducts) ->
        Ok(Cancelled(order, shortProducts), OrderCancelled(order, shortProducts))
    | Confirmed order, (StockWasReserved _ | StockWasShort _)
    | Cancelled(order, _), (StockWasReserved _ | StockWasShort _) -> Error(OrderAlreadyResolved order.OrderId)

let applyStockReservation (findOrder: FindOrder) (saveResolvedOrder: SaveResolvedOrder) : ApplyStockReservationWorkflow =
    fun outcome ->
        asyncResult {
            let orderId = StockReservationOutcome.orderId outcome
            let! found = findOrder orderId |> Async.map Ok
            let! currentState = found |> Result.requireSome (OrderNotFound orderId)
            let! newState, applied = resolve currentState outcome
            do! saveResolvedOrder newState applied |> Async.map Ok
            return applied
        }
