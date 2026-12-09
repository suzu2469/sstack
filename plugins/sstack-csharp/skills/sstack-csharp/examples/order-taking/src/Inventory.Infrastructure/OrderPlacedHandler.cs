using Inventory.Domain.ReserveStock;
using Messaging;
using Microsoft.Extensions.Logging;
using Ordering.Contracts;
using SharedKernel;

namespace Inventory.Infrastructure;

/// <summary>
/// 注文コンテキストの OrderPlaced イベントを受けて、在庫を引き当てるワークフローを呼ぶ（ルール15）。
/// ここでするのは、腐敗防止層での変換・重複配信の除外・ワークフローの呼び出しだけ。
/// ハンドラーはメッセージごとのスコープで作られるので、ワークフローの依存（StockStore）と同じ InventorySession を使う。
/// </summary>
internal sealed class OrderPlacedHandler(
    InventorySession session, ReserveStockWorkflow reserveStock, ILogger<OrderPlacedHandler> logger)
    : MessageHandler<OrderPlacedDto>
{
    protected override Task<HandlingOutcome> HandleAsync(Guid messageId, OrderPlacedDto orderPlaced) =>
        Inbox.ReceiveOnceAsync(session, messageId, async () =>
        {
            var result = await reserveStock(ToCommand(orderPlaced));

            // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す
            //（本番ではデッドレターに送って調査する）。例外だけが何も反映されずに終わり、もう一度配信される。
            if (result is Err<ValidationError> err)
                logger.LogWarning("引き当てできない注文データです: {OrderId} {Error}", orderPlaced.OrderId, err.Error.Message);
        });

    // 腐敗防止層（ルール12）: 注文の公開契約 → 在庫の言葉のコマンド
    private static ReserveStockCommand ToCommand(OrderPlacedDto orderPlaced) =>
        new(orderPlaced.OrderId,
            orderPlaced.Lines.Select(line => new UnvalidatedReservationLine(line.ProductCode, line.Quantity)).ToList());
}
