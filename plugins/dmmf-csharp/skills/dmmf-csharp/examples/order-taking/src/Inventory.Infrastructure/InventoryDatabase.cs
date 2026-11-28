using Messaging;

namespace Inventory.Infrastructure;

/// <summary>
/// 在庫コンテキストの DB（本番では DB そのもの）。
/// 在庫・アウトボックス・処理済みメッセージを同じ DB に置く。書き込みは InventorySession からまとめて反映する（ルール15）。
/// </summary>
public sealed class InventoryDatabase : IOutboxSource
{
    private readonly object gate = new();
    private readonly Dictionary<string, decimal> stock = new()
    {
        ["W1234"] = 100m,
        ["W5678"] = 5m,
        ["G123"] = 50m,
    };
    private readonly List<OutboxMessage> outbox = [];
    private readonly HashSet<Guid> dispatched = [];
    private readonly HashSet<Guid> processedMessages = [];

    /// <summary>コミット済みの在庫数を読む</summary>
    public decimal AvailableOf(string productCode)
    {
        lock (gate) return stock.GetValueOrDefault(productCode);
    }

    public bool IsProcessed(Guid messageId)
    {
        lock (gate) return processedMessages.Contains(messageId);
    }

    /// <summary>変更をまとめて、すべて反映する（1つのトランザクション）</summary>
    internal void Commit(
        IReadOnlyCollection<KeyValuePair<string, decimal>> stockLevels,
        IReadOnlyCollection<OutboxMessage> messages,
        IReadOnlyCollection<Guid> processed)
    {
        lock (gate)
        {
            foreach (var (code, quantity) in stockLevels)
                stock[code] = quantity;
            outbox.AddRange(messages);
            processedMessages.UnionWith(processed);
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
