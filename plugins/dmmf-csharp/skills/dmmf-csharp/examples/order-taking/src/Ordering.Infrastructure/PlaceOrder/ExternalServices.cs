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
