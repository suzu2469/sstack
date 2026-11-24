using OrderTaking.Common;
using OrderTaking.PlaceOrder;

namespace OrderTaking.Api.PlaceOrder;

// インフラ層の仮実装。本番では DB や外部 API を呼ぶ実装に差し替える。
// ドメイン側は delegate の型しか知らないので、差し替えてもドメインは変わらない。

internal static class FakeProductCatalog
{
    private static readonly Dictionary<string, decimal> Prices = new()
    {
        ["W1234"] = 10m,
        ["W5678"] = 25m,
        ["G123"] = 3.5m,
    };

    public static bool Exists(ProductCode productCode) => Prices.ContainsKey(productCode.Code);

    // ドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    public static Price GetPrice(ProductCode productCode) =>
        Price.Create("Price", Prices[productCode.Code]).ValueOrThrow();
}

internal static class FakeAddressService
{
    public static Task<Result<CheckedAddress, AddressValidationError>> Check(UnvalidatedAddress address) =>
        Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
            string.IsNullOrWhiteSpace(address.City)
                ? new Err<AddressValidationError>(new AddressNotFound())
                : new Ok<CheckedAddress>(new CheckedAddress(
                    address.AddressLine1, address.AddressLine2, address.City, address.ZipCode)));
}

internal static class FakeEmailService
{
    public static Task<SendResult> Send(OrderAcknowledgment acknowledgment)
    {
        Console.WriteLine($"[メール送信] {acknowledgment.EmailAddress.Value}: {acknowledgment.Letter.Value}");
        return Task.FromResult<SendResult>(new Sent());
    }
}
