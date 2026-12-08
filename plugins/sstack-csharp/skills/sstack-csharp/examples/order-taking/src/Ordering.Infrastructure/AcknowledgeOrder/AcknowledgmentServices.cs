using Microsoft.Extensions.Logging;
using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;

namespace Ordering.Infrastructure.AcknowledgeOrder;

// 確認メールのワークフローの依存のうち、外部サービスの実装。

/// <summary>
/// メール送信サービス（外の世界）のクライアント。本番では送信サービスの SDK や HttpClient で実装する。
/// 送信サービスが受け付けたら true、受け付けなかったら（一時的な障害、送信数の上限など）false を返す。
/// </summary>
public interface IMailServiceClient
{
    Task<bool> SendAsync(string toAddress, string htmlBody);
}

/// <summary>メール送信サービスの仮実装（ログに出して、いつも受け付ける）</summary>
internal sealed class LoggingMailServiceClient(ILogger<LoggingMailServiceClient> logger) : IMailServiceClient
{
    public Task<bool> SendAsync(string toAddress, string htmlBody)
    {
        logger.LogInformation("確認メールを送信しました: {EmailAddress} {Letter}", toAddress, htmlBody);
        return Task.FromResult(true);
    }
}

/// <summary>メール送信。送信サービスの答えを、ワークフローの言葉（SendResult）に変換する</summary>
internal sealed class EmailSender(IMailServiceClient mailService)
{
    // SendOrderAcknowledgment に合うメソッド
    public async Task<SendResult> SendAsync(OrderAcknowledgment acknowledgment) =>
        await mailService.SendAsync(acknowledgment.EmailAddress.Value, acknowledgment.Letter.Value)
            ? new Sent()
            : new NotSent();
}

/// <summary>確認メールの本文（I/O を伴わないので static でよい）</summary>
internal static class AcknowledgmentLetter
{
    // CreateOrderAcknowledgmentLetter に合うメソッド
    public static HtmlString Create(PricedOrder order) =>
        new($"<p>ご注文 {order.OrderId.Value} を承りました。</p>");
}
