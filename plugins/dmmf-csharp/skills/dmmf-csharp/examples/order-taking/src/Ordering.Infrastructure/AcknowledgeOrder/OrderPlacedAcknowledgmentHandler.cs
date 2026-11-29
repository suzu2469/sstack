using Messaging;
using Microsoft.Extensions.Logging;
using Ordering.Contracts;
using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Infrastructure.AcknowledgeOrder;

/// <summary>
/// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
/// ここでするのは、DTO の変換とワークフローの呼び出しだけ。
/// 他のハンドラーと違い Inbox.ReceiveOnceAsync を使わない。メール送信は SaveChanges に入れられないので、
/// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。
/// </summary>
internal sealed class OrderPlacedAcknowledgmentHandler(
    AcknowledgeOrderWorkflow acknowledgeOrder, ILogger<OrderPlacedAcknowledgmentHandler> logger)
    : MessageHandler<OrderPlacedDto>
{
    protected override async Task HandleAsync(Guid messageId, OrderPlacedDto orderPlaced)
    {
        // 自分が保存した注文の ID なので、ここでの失敗はプログラミングエラー
        var orderId = OrderId.Create("OrderId", orderPlaced.OrderId).ValueOrThrow();

        var result = await acknowledgeOrder(new AcknowledgeOrderCommand(orderId));
        if (result is Err<OrderNotFound> err)
            logger.LogWarning("確認メールを送れませんでした: 注文 {OrderId} が見つかりません", err.Error.OrderId.Value);
    }
}
