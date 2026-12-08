using Messaging;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure;

/// <summary>
/// 注文コンテキストの DB（本番では DB そのもの）。
/// 注文・アウトボックス・処理済みメッセージを同じ DB に置く。書き込みは OrderingSession からまとめて反映する（ルール15）。
/// ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
/// </summary>
public sealed class OrderingDatabase : IOutboxSource
{
    private readonly object gate = new();
    private readonly Dictionary<string, OrderState> orders = [];
    private readonly List<OutboxMessage> outbox = [];
    private readonly HashSet<Guid> dispatched = [];
    private readonly HashSet<Guid> processedMessages = [];
    private readonly HashSet<string> acknowledgedOrders = [];

    /// <summary>コミット済みの注文を読む</summary>
    public bool TryFindOrder(string orderId, out OrderState order)
    {
        lock (gate) return orders.TryGetValue(orderId, out order);
    }

    public bool IsProcessed(Guid messageId)
    {
        lock (gate) return processedMessages.Contains(messageId);
    }

    /// <summary>コミット済みの記録で、確認メールを送ったかを読む</summary>
    public bool IsAcknowledged(string orderId)
    {
        lock (gate) return acknowledgedOrders.Contains(orderId);
    }

    /// <summary>変更をまとめて、すべて反映する（1つのトランザクション）</summary>
    internal void Commit(
        IReadOnlyCollection<OrderState> savedOrders,
        IReadOnlyCollection<OutboxMessage> messages,
        IReadOnlyCollection<Guid> processed,
        IReadOnlyCollection<string> acknowledged)
    {
        lock (gate)
        {
            foreach (var order in savedOrders)
                orders[order.OrderId.Value] = order;
            outbox.AddRange(messages);
            processedMessages.UnionWith(processed);
            acknowledgedOrders.UnionWith(acknowledged);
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
}
