using Messaging;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure;

/// <summary>
/// 注文コンテキストの DB（本番では DbContext と DbTransaction）。
/// 注文・アウトボックス・処理済みメッセージを同じ DB に置き、Commit で1つのトランザクションとしてまとめて反映する（ルール15）。
/// ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
/// </summary>
public sealed class OrderingDatabase : IOutboxSource
{
    private readonly object gate = new();
    private readonly Dictionary<string, OrderState> orders = [];
    private readonly List<OutboxMessage> outbox = [];
    private readonly HashSet<Guid> dispatched = [];
    private readonly HashSet<Guid> processedMessages = [];

    public bool TryFindOrder(string orderId, out OrderState order)
    {
        lock (gate) return orders.TryGetValue(orderId, out order);
    }

    public bool IsProcessed(Guid messageId)
    {
        lock (gate) return processedMessages.Contains(messageId);
    }

    /// <summary>変更をまとめて、すべて反映するか、何も反映しないかのどちらかにする</summary>
    public void Commit(Action<Transaction> changes)
    {
        var transaction = new Transaction();
        changes(transaction);
        lock (gate)
        {
            foreach (var order in transaction.Orders)
                orders[order.OrderId.Value] = order;
            outbox.AddRange(transaction.Messages);
            processedMessages.UnionWith(transaction.Processed);
        }
    }

    public IReadOnlyList<OutboxMessage> GetPending()
    {
        lock (gate) return outbox.Where(m => !dispatched.Contains(m.Id)).ToList();
    }

    public void MarkDispatched(Guid messageId)
    {
        lock (gate) dispatched.Add(messageId);
    }

    public sealed class Transaction
    {
        internal List<OrderState> Orders { get; } = [];
        internal List<OutboxMessage> Messages { get; } = [];
        internal List<Guid> Processed { get; } = [];

        public void SaveOrder(OrderState order) => Orders.Add(order);
        public void AddToOutbox(object payload) => Messages.Add(OutboxMessage.Create(payload, DateTimeOffset.UtcNow));
        public void MarkProcessed(Guid messageId) => Processed.Add(messageId);
    }
}
