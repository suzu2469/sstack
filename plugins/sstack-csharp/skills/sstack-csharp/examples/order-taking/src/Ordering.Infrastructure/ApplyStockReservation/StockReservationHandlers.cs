using Inventory.Contracts;
using Messaging;
using Microsoft.Extensions.Logging;
using Ordering.Domain.ApplyStockReservation;
using SharedKernel;

namespace Ordering.Infrastructure.ApplyStockReservation;

// 在庫コンテキストのイベントを受けて、ワークフローを呼ぶ（ルール15）。
// ここでするのは、腐敗防止層での変換・重複配信の除外・ワークフローの呼び出しだけ。
// 確定するか取り消すかの判断も、保存も、ワークフローが行う。
// ハンドラーはメッセージごとのスコープで作られるので、ワークフローの依存（OrderStore）と同じ OrderingSession を使う。

/// <summary>在庫が引き当てられた → 注文を確定する</summary>
internal sealed class StockReservedHandler(
    OrderingSession session, ApplyStockReservationWorkflow apply, ILogger<StockReservedHandler> logger)
    : MessageHandler<StockReservedDto>
{
    protected override Task<HandlingOutcome> HandleAsync(Guid messageId, StockReservedDto reserved) =>
        StockReservationReceiver.ReceiveAsync(session, apply, logger, messageId, InventoryAdapter.ToOutcome(reserved));
}

/// <summary>在庫が足りなかった → 注文を取り消す</summary>
internal sealed class StockReservationFailedHandler(
    OrderingSession session, ApplyStockReservationWorkflow apply, ILogger<StockReservationFailedHandler> logger)
    : MessageHandler<StockReservationFailedDto>
{
    protected override Task<HandlingOutcome> HandleAsync(Guid messageId, StockReservationFailedDto failed) =>
        StockReservationReceiver.ReceiveAsync(session, apply, logger, messageId, InventoryAdapter.ToOutcome(failed));
}

internal static class StockReservationReceiver
{
    public static Task<HandlingOutcome> ReceiveAsync(
        OrderingSession session,
        ApplyStockReservationWorkflow apply,
        ILogger logger,
        Guid messageId,
        StockReservationOutcome outcome) =>
        Inbox.ReceiveOnceAsync(session, messageId, async () =>
        {
            var result = await apply(outcome);

            // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。
            // 例外（インフラの障害）だけが何も反映されずに終わり、もう一度配信される。
            if (result is Err<ApplyStockReservationError> err)
                logger.LogWarning("在庫の引き当て結果を反映しませんでした: {Error}", err.Error);
        });
}
