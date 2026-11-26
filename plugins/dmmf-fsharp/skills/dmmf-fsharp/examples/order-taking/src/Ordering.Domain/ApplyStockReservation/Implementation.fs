/// 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
module Ordering.Domain.ApplyStockReservation.Implementation

open Ordering.Domain.Common

let applyStockReservation: ApplyStockReservationWorkflow =
    fun command ->
        match command.CurrentState, command.Outcome with
        | PendingStock order, StockWasReserved _ -> Ok(OrderConfirmed order)
        | PendingStock order, StockWasShort(_, shortProducts) -> Ok(OrderCancelled(order, shortProducts))
        | Confirmed order, (StockWasReserved _ | StockWasShort _)
        | Cancelled(order, _), (StockWasReserved _ | StockWasShort _) -> Error(OrderAlreadyResolved order.OrderId)
