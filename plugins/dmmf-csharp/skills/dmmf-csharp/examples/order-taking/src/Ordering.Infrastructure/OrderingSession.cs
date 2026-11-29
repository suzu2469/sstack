using Messaging;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure;

/// <summary>
/// 1つのリクエスト（または1つのメッセージ）の中の読み書き（本番では Scoped の DbContext）。
/// 書き込みはためておき、SaveChangesAsync で1つのトランザクションとしてまとめて反映する。
/// 例外でスコープが終われば、ためた変更は捨てられる（何も反映されない）。
/// </summary>
internal sealed class OrderingSession(OrderingDatabase database) : IInbox
{
    private readonly Dictionary<string, OrderState> orders = [];
    private readonly List<OutboxMessage> outbox = [];
    private readonly HashSet<Guid> processed = [];
    private readonly HashSet<string> acknowledged = [];

    /// <summary>まだ反映していない変更も含めて、注文を読む</summary>
    public OrderState? FindOrder(string orderId)
    {
        if (orders.TryGetValue(orderId, out var staged)) return staged;
        if (database.TryFindOrder(orderId, out var saved)) return saved;
        return null;
    }

    public void SaveOrder(OrderState order) => orders[order.OrderId.Value] = order;

    public void AddToOutbox(object payload) => outbox.Add(OutboxMessage.Create(payload, DateTimeOffset.UtcNow));

    public bool IsProcessed(Guid messageId) => processed.Contains(messageId) || database.IsProcessed(messageId);

    public void MarkProcessed(Guid messageId) => processed.Add(messageId);

    public bool IsAcknowledged(string orderId) => acknowledged.Contains(orderId) || database.IsAcknowledged(orderId);

    public void MarkAcknowledged(string orderId) => acknowledged.Add(orderId);

    public Task SaveChangesAsync()
    {
        database.Commit(orders.Values.ToList(), outbox.ToList(), processed.ToList(), acknowledged.ToList());
        orders.Clear();
        outbox.Clear();
        processed.Clear();
        acknowledged.Clear();
        return Task.CompletedTask;
    }
}
