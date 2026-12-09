using System.Diagnostics;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.ApplyStockReservation;

// 読み込み → 判断（純粋関数）→ 保存
public static class ApplyStockReservationImplementation
{
    public static ApplyStockReservationWorkflow Create(FindOrder findOrder, SaveResolvedOrder saveResolvedOrder) =>
        async outcome =>
        {
            var current = await findOrder(outcome.OrderId);
            if (!current.HasValue)
                return new Err<ApplyStockReservationError>(new OrderNotFound(outcome.OrderId));

            return await Resolve(current.GetValueOrDefault(), outcome).MapAsync(async applied =>
            {
                await saveResolvedOrder(NewState(applied), applied);
                return applied;
            });
        };

    // 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
    private static Result<ApplyStockReservationEvent, ApplyStockReservationError> Resolve(
        OrderState currentState, StockReservationOutcome outcome) => currentState switch
    {
        PendingStockOrder pending => new Ok<ApplyStockReservationEvent>(Decide(pending, outcome)),
        ConfirmedOrder confirmed => AlreadyResolved(confirmed.Order.OrderId),
        CancelledOrder cancelled => AlreadyResolved(cancelled.Order.OrderId),
        null => throw new UnreachableException(),
    };

    private static ApplyStockReservationEvent Decide(PendingStockOrder pending, StockReservationOutcome outcome) =>
        outcome switch
        {
            StockWasReserved => new OrderConfirmed(new ConfirmedOrder(pending.Order)),
            StockWasShort shortage => new OrderCancelled(new CancelledOrder(pending.Order, shortage.ShortProducts)),
            null => throw new UnreachableException(),
        };

    private static OrderState NewState(ApplyStockReservationEvent applied) => applied switch
    {
        OrderConfirmed e => e.Order,
        OrderCancelled e => e.Order,
        null => throw new UnreachableException(),
    };

    private static Result<ApplyStockReservationEvent, ApplyStockReservationError> AlreadyResolved(OrderId orderId) =>
        new Err<ApplyStockReservationError>(new OrderAlreadyResolved(orderId));
}
