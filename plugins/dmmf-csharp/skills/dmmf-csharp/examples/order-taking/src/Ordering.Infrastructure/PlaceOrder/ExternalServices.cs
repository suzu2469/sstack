using Microsoft.Extensions.Logging;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure.PlaceOrder;

// 外部サービスの実装。DI に登録され、コンストラクタ注入で DbContext や HttpClient、ILogger などを受け取る。
// 製品の情報は別のコンテキスト（カタログ）から取るので、ここではなく CatalogAdapter.cs にある。
// ここでは仮実装だが、本番では DB や外部 API を呼ぶ実装に差し替える。
// ドメインのインターフェースを実装する必要はない。ドメインの delegate 型に合うメソッドを用意すればよい。

/// <summary>住所確認サービスのクライアント（本番では HttpClient を受け取る）</summary>
internal sealed class AddressValidationClient
{
    // CheckAddressExists に合うメソッド
    public Task<Result<CheckedAddress, AddressValidationError>> CheckAsync(UnvalidatedAddress address) =>
        Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
            string.IsNullOrWhiteSpace(address.City)
                ? new Err<AddressValidationError>(new AddressNotFound())
                : new Ok<CheckedAddress>(new CheckedAddress(
                    address.AddressLine1, address.AddressLine2, address.City, address.ZipCode)));
}

/// <summary>メール送信（本番ではメール送信サービスのクライアントを受け取る）</summary>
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
