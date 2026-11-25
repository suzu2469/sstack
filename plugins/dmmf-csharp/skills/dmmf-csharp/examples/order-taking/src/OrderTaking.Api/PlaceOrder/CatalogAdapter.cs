using OrderTaking.Catalog;
using OrderTaking.Common;
using OrderTaking.PlaceOrder;

namespace OrderTaking.Api.PlaceOrder;

/// <summary>
/// 腐敗防止層（ルール12）。
/// カタログ コンテキストの公開 API（ProductQueries）を、注文コンテキストが宣言した delegate 型に合わせて変換する。
/// 注文のドメインはカタログを知らず、カタログも注文を知らない。両者をつなぐのはここだけ。
/// カタログ側の契約が変わっても、直すのはこのクラスだけで済む。
/// </summary>
internal sealed class CatalogAdapter(ProductQueries products)
{
    // CheckProductCodeExists に合うメソッド
    public bool Exists(ProductCode productCode) =>
        products.FindByCode(productCode.Code) is not null;

    // GetProductPrice に合うメソッド
    // 注文のドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    public Price GetPrice(ProductCode productCode) =>
        products.FindByCode(productCode.Code) is { } product
            ? Price.Create("Price", product.UnitPrice).ValueOrThrow()
            : throw new InvalidOperationException($"存在確認済みのはずの製品が見つかりません: {productCode.Code}");
}
