using System.Diagnostics;
using Inventory.Contracts;
using Messaging;
using Ordering.Contracts;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Infrastructure.ApplyStockReservation;

/// <summary>在庫が引き当てられた → 注文を確定する</summary>
internal sealed class StockReservedHandler(OrderingDatabase database, ApplyStockReservationWorkflow apply)
    : MessageHandler<StockReservedDto>
{
    protected override Task HandleAsync(Guid messageId, StockReservedDto reserved)
    {
        StockReservationApplier.Apply(database, apply, messageId, reserved.OrderId, InventoryAdapter.ToOutcome(reserved));
        return Task.CompletedTask;
    }
}

/// <summary>在庫が足りなかった → 注文を取り消す</summary>
internal sealed class StockReservationFailedHandler(OrderingDatabase database, ApplyStockReservationWorkflow apply)
    : MessageHandler<StockReservationFailedDto>
{
    protected override Task HandleAsync(Guid messageId, StockReservationFailedDto failed)
    {
        StockReservationApplier.Apply(database, apply, messageId, failed.OrderId, InventoryAdapter.ToOutcome(failed));
        return Task.CompletedTask;
    }
}

/// <summary>
/// 読み込み → 純粋なワークフロー → 書き込み（ルール15）。
/// 注文の新しい状態・公開イベント・処理済みの記録を、1つのトランザクションで保存する。
/// </summary>
internal static class StockReservationApplier
{
    public static void Apply(
        OrderingDatabase database,
        ApplyStockReservationWorkflow apply,
        Guid messageId,
        string orderId,
        StockReservationOutcome outcome)
    {
        // 同じメッセージが2回届いても、2回反映しない（冪等）
        if (database.IsProcessed(messageId)) return;

        // 注文はアウトボックスより先に（同じトランザクションで）保存されているので、必ず見つかる
        if (!database.TryFindOrder(orderId, out var currentState))
            throw new InvalidOperationException($"注文 {orderId} が見つかりません");

        var result = apply(new ApplyStockReservationCommand(currentState, outcome));

        database.Commit(transaction =>
        {
            transaction.MarkProcessed(messageId);
            switch (result)
            {
                case Ok<ApplyStockReservationEvent> ok:
                    transaction.SaveOrder(NewState(ok.Value));
                    transaction.AddToOutbox(ToContract(ok.Value));
                    break;
                case Err<OrderAlreadyResolved>:
                    // すでに確定・取り消し済み。重複配信などで起こりうるので、処理済みにして何もしない
                    break;
                case null:
                    throw new UnreachableException();
            }
        });
    }

    private static OrderState NewState(ApplyStockReservationEvent applied) => applied switch
    {
        OrderConfirmed e => e.Order,
        OrderCancelled e => e.Order,
        null => throw new UnreachableException(),
    };

    private static object ToContract(ApplyStockReservationEvent applied) => applied switch
    {
        OrderConfirmed e => new OrderConfirmedDto(e.Order.Order.OrderId.Value),
        OrderCancelled e => new OrderCancelledDto(
            e.Order.Order.OrderId.Value, e.Order.ShortProducts.Select(p => p.Code).ToList()),
        null => throw new UnreachableException(),
    };
}
