using Microsoft.Extensions.Logging;
using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure.AcknowledgeOrder;

// 確認メールのワークフローの依存のうち、外部サービスの実装（本番ではメール送信サービスのクライアントを受け取る）。

/// <summary>メール送信</summary>
internal sealed class EmailSender(ILogger<EmailSender> logger)
{
    // SendOrderAcknowledgment に合うメソッド
    public Task<SendResult> SendAsync(OrderAcknowledgment acknowledgment)
    {
        logger.LogInformation(
            "確認メールを送信しました: {EmailAddress} {Letter}",
            acknowledgment.EmailAddress.Value,
            acknowledgment.Letter.Value);
        return Task.FromResult<SendResult>(new Sent());
    }
}

/// <summary>確認メールの本文（I/O を伴わないので static でよい）</summary>
internal static class AcknowledgmentLetter
{
    // CreateOrderAcknowledgmentLetter に合うメソッド
    public static HtmlString Create(PricedOrder order) =>
        new($"<p>ご注文 {order.OrderId.Value} を承りました。</p>");
}
