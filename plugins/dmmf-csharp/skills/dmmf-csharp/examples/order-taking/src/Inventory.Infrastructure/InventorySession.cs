using Messaging;

namespace Inventory.Infrastructure;

/// <summary>
/// 1つのメッセージの中の読み書き（本番では Scoped の DbContext）。
/// 書き込みはためておき、SaveChangesAsync で1つのトランザクションとしてまとめて反映する。
/// 例外でスコープが終われば、ためた変更は捨てられる（何も反映されない）。
/// </summary>
internal sealed class InventorySession(InventoryDatabase database) : IInbox
{
    private readonly Dictionary<string, decimal> stock = [];
    private readonly List<OutboxMessage> outbox = [];
    private readonly HashSet<Guid> processed = [];

    /// <summary>まだ反映していない変更も含めて、在庫数を読む</summary>
    public decimal AvailableOf(string productCode) =>
        stock.TryGetValue(productCode, out var staged) ? staged : database.AvailableOf(productCode);

    public void SetStock(string productCode, decimal quantity) => stock[productCode] = quantity;

    public void AddToOutbox(object payload) => outbox.Add(OutboxMessage.Create(payload, DateTimeOffset.UtcNow));

    public bool IsProcessed(Guid messageId) => processed.Contains(messageId) || database.IsProcessed(messageId);

    public void MarkProcessed(Guid messageId) => processed.Add(messageId);

    public Task SaveChangesAsync()
    {
        database.Commit(stock.ToList(), outbox.ToList(), processed.ToList());
        stock.Clear();
        outbox.Clear();
        processed.Clear();
        return Task.CompletedTask;
    }
}
