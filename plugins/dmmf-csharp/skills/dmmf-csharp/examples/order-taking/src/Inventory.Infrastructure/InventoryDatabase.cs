using Messaging;

namespace Inventory.Infrastructure;

/// <summary>
/// 在庫コンテキストの DB（本番では DbContext と DbTransaction）。
/// 在庫・アウトボックス・処理済みメッセージを同じ DB に置き、Commit で1つのトランザクションとしてまとめて反映する（ルール15）。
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

    public decimal AvailableOf(string productCode)
    {
        lock (gate) return stock.GetValueOrDefault(productCode);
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
            foreach (var (code, quantity) in transaction.Decreases)
                stock[code] = stock.GetValueOrDefault(code) - quantity;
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
        internal List<(string Code, decimal Quantity)> Decreases { get; } = [];
        internal List<OutboxMessage> Messages { get; } = [];
        internal List<Guid> Processed { get; } = [];

        public void DecreaseStock(string productCode, decimal quantity) => Decreases.Add((productCode, quantity));
        public void AddToOutbox(object payload) => Messages.Add(OutboxMessage.Create(payload, DateTimeOffset.UtcNow));
        public void MarkProcessed(Guid messageId) => Processed.Add(messageId);
    }
}
