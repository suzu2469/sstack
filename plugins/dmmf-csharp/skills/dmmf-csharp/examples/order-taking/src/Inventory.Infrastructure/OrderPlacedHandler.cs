using System.Diagnostics;
using Inventory.Contracts;
using Inventory.Domain.ReserveStock;
using Messaging;
using Ordering.Contracts;
using SharedKernel;

namespace Inventory.Infrastructure;

/// <summary>
/// 注文コンテキストの OrderPlaced イベントを受けて在庫を引き当てる（ルール15）。
/// 読み込み → 純粋なワークフロー → 書き込み（在庫の減算・アウトボックス・処理済みの記録を1つのトランザクションで）。
/// </summary>
internal sealed class OrderPlacedHandler(InventoryDatabase database, ReserveStockWorkflow reserveStock)
    : MessageHandler<OrderPlacedDto>
{
    protected override Task HandleAsync(Guid messageId, OrderPlacedDto orderPlaced)
    {
        // 同じメッセージが2回届いても、2回引き当てない（冪等）
        if (database.IsProcessed(messageId)) return Task.CompletedTask;

        var result = reserveStock(ToCommand(orderPlaced));

        database.Commit(transaction =>
        {
            transaction.MarkProcessed(messageId);
            switch (result)
            {
                case Ok<ReserveStockEvent> ok:
                    Apply(transaction, ok.Value);
                    break;
                case Err<ValidationError>:
                    // 注文側で検証済みのデータなので、ここに来るのはプログラミングエラー。
                    // 本番ではデッドレターに送って調査する
                    throw new InvalidOperationException($"引き当てできない注文データです: {orderPlaced.OrderId}");
                case null:
                    throw new UnreachableException();
            }
        });

        return Task.CompletedTask;
    }

    // 腐敗防止層: 注文の公開契約 → 在庫の言葉のコマンド
    private static ReserveStockCommand ToCommand(OrderPlacedDto orderPlaced) =>
        new(orderPlaced.OrderId,
            orderPlaced.Lines.Select(line => new UnvalidatedReservationLine(line.ProductCode, line.Quantity)).ToList());

    private static void Apply(InventoryDatabase.Transaction transaction, ReserveStockEvent reserveEvent)
    {
        switch (reserveEvent)
        {
            case StockReserved reserved:
                foreach (var line in reserved.Lines)
                    transaction.DecreaseStock(line.ProductCode.Value, line.Quantity.Value);
                transaction.AddToOutbox(new StockReservedDto(reserved.Order.Value));
                break;
            case StockReservationFailed failed:
                transaction.AddToOutbox(new StockReservationFailedDto(
                    failed.Order.Value, failed.ShortProducts.Select(p => p.Value).ToList()));
                break;
            case null:
                throw new UnreachableException();
        }
    }
}
