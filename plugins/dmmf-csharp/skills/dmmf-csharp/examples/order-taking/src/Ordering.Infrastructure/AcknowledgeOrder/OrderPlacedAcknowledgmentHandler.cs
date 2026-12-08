using System.Diagnostics;
using Messaging;
using Microsoft.Extensions.Logging;
using Ordering.Contracts;
using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Infrastructure.AcknowledgeOrder;

/// <summary>
/// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
/// ここでするのは、DTO の変換、ワークフローの呼び出し、ワークフローの結果を配信への答えに変えることだけ。
/// 他のハンドラーと違い Inbox.ReceiveOnceAsync を使わない。メール送信は SaveChanges に入れられないので、
/// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。
/// 送信サービスが受け付けなかったら「あとで送り直す」と答え、OrderPlaced は配信済みにならずにもう一度届く
/// （docs/workflows/acknowledge-order.md の「決めたこと」）。
/// </summary>
internal sealed class OrderPlacedAcknowledgmentHandler(
    AcknowledgeOrderWorkflow acknowledgeOrder, ILogger<OrderPlacedAcknowledgmentHandler> logger)
    : MessageHandler<OrderPlacedDto>
{
    protected override async Task<HandlingOutcome> HandleAsync(Guid messageId, OrderPlacedDto orderPlaced)
    {
        // 自分が保存した注文の ID なので、ここでの失敗はプログラミングエラー
        var orderId = OrderId.Create("OrderId", orderPlaced.OrderId).ValueOrThrow();

        var result = await acknowledgeOrder(new AcknowledgeOrderCommand(orderId));
        return result switch
        {
            Ok<AcknowledgeOrderResult> ok => ToOutcome(ok.Value),
            Err<OrderNotFound> err => NotFound(err.Error),
            null => throw new UnreachableException(),
        };
    }

    // 送信サービスが受け付けなかったときだけ、あとで送り直す。送った・すでに送ってあったなら、処理し終えた
    private static HandlingOutcome ToOutcome(AcknowledgeOrderResult acknowledged) => acknowledged switch
    {
        OrderAcknowledgmentSent => new Handled(),
        AlreadyAcknowledged => new Handled(),
        AcknowledgmentNotSent => new RetryLater("送信サービスが確認メールを受け付けませんでした"),
        null => throw new UnreachableException(),
    };

    // 注文が見つからないのは、もう一度届いても変わらないので、記録だけ残して処理し終える
    private HandlingOutcome NotFound(OrderNotFound error)
    {
        logger.LogWarning("確認メールを送れませんでした: 注文 {OrderId} が見つかりません", error.OrderId.Value);
        return new Handled();
    }
}
