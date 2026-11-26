using System.Diagnostics;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.ApplyStockReservation;

// 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
public static class ApplyStockReservationImplementation
{
    public static ApplyStockReservationWorkflow Create() =>
        command => command.CurrentState switch
        {
            PendingStockOrder pending => Apply(pending, command.Outcome),
            ConfirmedOrder confirmed => AlreadyResolved(confirmed.Order.OrderId),
            CancelledOrder cancelled => AlreadyResolved(cancelled.Order.OrderId),
            null => throw new UnreachableException(),
        };

    private static Result<ApplyStockReservationEvent, OrderAlreadyResolved> Apply(
        PendingStockOrder pending, StockReservationOutcome outcome) => outcome switch
    {
        StockWasReserved => new Ok<ApplyStockReservationEvent>(
            new OrderConfirmed(new ConfirmedOrder(pending.Order))),
        StockWasShort shortage => new Ok<ApplyStockReservationEvent>(
            new OrderCancelled(new CancelledOrder(pending.Order, shortage.ShortProducts))),
        null => throw new UnreachableException(),
    };

    private static Result<ApplyStockReservationEvent, OrderAlreadyResolved> AlreadyResolved(OrderId orderId) =>
        new Err<OrderAlreadyResolved>(new OrderAlreadyResolved(orderId));
}
