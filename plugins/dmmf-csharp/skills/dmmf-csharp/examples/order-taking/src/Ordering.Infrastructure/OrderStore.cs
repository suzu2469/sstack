using System.Diagnostics;
using Ordering.Contracts;
using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure.PlaceOrder;

namespace Ordering.Infrastructure;

/// <summary>
/// ワークフローの依存（I/O）の実装。ドメインが delegate として宣言したものに合うメソッドを用意する（ルール7）。
/// ここに書くのは「どう読み書きするか」だけ。何をいつ保存するかはワークフローが決める。
/// </summary>
internal sealed class OrderStore(OrderingSession session)
{
    // FindOrder に合うメソッド
    public Task<OrderState?> FindAsync(OrderId orderId) => Task.FromResult(session.FindOrder(orderId.Value));

    // SavePlacedOrder に合うメソッド: 注文の保存とイベントのアウトボックスへの記録を、1つのトランザクションで行う
    public Task SavePlacedAsync(PendingStockOrder order, IReadOnlyList<PlaceOrderEvent> events)
    {
        session.SaveOrder(order);
        foreach (var placed in events)
            session.AddToOutbox(EventMapping.ToContract(placed).Data);
        return session.SaveChangesAsync();
    }

    // SaveResolvedOrder に合うメソッド
    public Task SaveResolvedAsync(OrderState order, ApplyStockReservationEvent applied)
    {
        session.SaveOrder(order);
        session.AddToOutbox(ToContract(applied));
        return session.SaveChangesAsync();
    }

    // WasAcknowledged に合うメソッド
    public Task<bool> WasAcknowledgedAsync(OrderId orderId) => Task.FromResult(session.IsAcknowledged(orderId.Value));

    // SaveAcknowledgment に合うメソッド: 送った記録と公開イベントのアウトボックスへの記録を、1つのトランザクションで行う
    public Task SaveAcknowledgmentAsync(OrderAcknowledgmentSent acknowledgment)
    {
        session.MarkAcknowledged(acknowledgment.OrderId.Value);
        session.AddToOutbox(new OrderAcknowledgmentSentDto(acknowledgment.OrderId.Value, acknowledgment.EmailAddress.Value));
        return session.SaveChangesAsync();
    }

    // ルール8: ドメインイベント → 公開契約（Contracts）
    private static object ToContract(ApplyStockReservationEvent applied) => applied switch
    {
        OrderConfirmed e => new OrderConfirmedDto(e.Order.Order.OrderId.Value),
        OrderCancelled e => new OrderCancelledDto(
            e.Order.Order.OrderId.Value, e.Order.ShortProducts.Select(p => p.Code).ToList()),
        null => throw new UnreachableException(),
    };
}
