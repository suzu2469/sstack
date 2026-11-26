using Catalog.Contracts;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure.PlaceOrder;

/// <summary>
/// 腐敗防止層（ルール12）。
/// カタログ コンテキストの公開契約（Catalog.Contracts の ICatalogQueries）を、
/// 注文コンテキストが宣言した delegate 型（CheckProductCodeExists、GetProductPrice）に合わせて変換する。
/// 注文が参照するのはカタログの Contracts だけで、カタログの Domain や Infrastructure には依存しない。
/// カタログ側の契約が変わっても、直すのはこのクラスだけで済む。
/// </summary>
internal sealed class CatalogAdapter(ICatalogQueries catalog)
{
    // CheckProductCodeExists に合うメソッド
    public bool Exists(ProductCode productCode) =>
        catalog.FindOrderableByCode(productCode.Code) is not null;

    // GetProductPrice に合うメソッド
    // 注文のドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    public Price GetPrice(ProductCode productCode) =>
        catalog.FindOrderableByCode(productCode.Code) is { } product
            ? Price.Create("Price", product.UnitPrice).ValueOrThrow()
            : throw new InvalidOperationException($"存在確認済みのはずの製品が見つかりません: {productCode.Code}");
}
