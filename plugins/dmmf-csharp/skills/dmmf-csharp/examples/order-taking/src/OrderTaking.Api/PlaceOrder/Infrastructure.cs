using OrderTaking.Common;
using OrderTaking.PlaceOrder;

namespace OrderTaking.Api.PlaceOrder;

// インフラ層の実装。DI に登録され、コンストラクタ注入で DbContext や HttpClient、ILogger などを受け取る。
// ここでは仮実装だが、本番では DB や外部 API を呼ぶ実装に差し替える。
// ドメインのインターフェースを実装する必要はない。ドメインの delegate 型に合うメソッドを用意すればよい。

/// <summary>製品カタログ（本番では DbContext を受け取る）</summary>
internal sealed class ProductCatalog
{
    private static readonly Dictionary<string, decimal> Prices = new()
    {
        ["W1234"] = 10m,
        ["W5678"] = 25m,
        ["G123"] = 3.5m,
    };

    // CheckProductCodeExists に合うメソッド
    public bool Exists(ProductCode productCode) => Prices.ContainsKey(productCode.Code);

    // GetProductPrice に合うメソッド。
    // ドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    public Price GetPrice(ProductCode productCode) =>
        Price.Create("Price", Prices[productCode.Code]).ValueOrThrow();
}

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
