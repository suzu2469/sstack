using Catalog.Domain.Common;
using Catalog.Domain.QuotePrice;
using Catalog.Domain.RegisterProduct;
using SharedKernel;

namespace OrderTaking.Tests;

// カタログのワークフローとポリシーのテスト。依存はラムダで渡す
public class CatalogTests
{
    private static readonly Actor Admin = new CatalogAdmin(UserId.Create("UserId", "admin-1").ValueOrThrow());
    private static readonly Actor Shopper = new Customer(UserId.Create("UserId", "user-1").ValueOrThrow());

    private static Product CreateProduct(string code, decimal unitPrice, bool published) =>
        new(
            CatalogProductCode.Create("ProductCode", code).ValueOrThrow(),
            ProductName.Create("Name", $"製品 {code}").ValueOrThrow(),
            UnitPrice.Create("UnitPrice", unitPrice).ValueOrThrow(),
            published ? new Published() : new Hidden());

    // ---- ポリシー ----

    [Fact]
    public void 非公開の製品はカタログ管理者だけが見られる()
    {
        Assert.True(ProductAccessPolicy.CanView(Admin, new Hidden()));
        Assert.False(ProductAccessPolicy.CanView(Shopper, new Hidden()));
        Assert.False(ProductAccessPolicy.CanView(new Anonymous(), new Hidden()));
        Assert.True(ProductAccessPolicy.CanView(new Anonymous(), new Published()));
    }

    // ---- 製品の登録（コマンドのワークフロー） ----

    private static RegisterProductWorkflow CreateRegisterProduct(params string[] existingCodes) =>
        RegisterProductImplementation.Create(productCodeExists: code => existingCodes.Contains(code.Value));

    private static RegisterProductCommand Command(Actor actor, string code = "W9999") =>
        new(actor, new UnvalidatedProduct(code, "新しいウィジェット", 12m, Publish: false));

    [Fact]
    public void カタログ管理者なら登録できてイベントが返る()
    {
        var result = CreateRegisterProduct()(Command(Admin));

        var registered = Assert.IsType<Ok<ProductRegistered>>(result.Value).Value;
        Assert.Equal("W9999", registered.Product.Code.Value);
        Assert.IsType<Hidden>(registered.Product.Visibility.Value);
    }

    [Fact]
    public void 顧客は登録できない()
    {
        var result = CreateRegisterProduct()(Command(Shopper));

        var error = Assert.IsType<Err<RegisterProductError>>(result.Value).Error;
        Assert.IsType<NotAuthorized>(error.Value);
    }

    [Fact]
    public void 登録済みの製品コードは登録できない()
    {
        var result = CreateRegisterProduct("W9999")(Command(Admin));

        var error = Assert.IsType<Err<RegisterProductError>>(result.Value).Error;
        Assert.IsType<DuplicateProductCode>(error.Value);
    }

    [Fact]
    public void 製品コードの形式が不正なら検証エラー()
    {
        var result = CreateRegisterProduct()(Command(Admin, code: "X1"));

        var error = Assert.IsType<Err<RegisterProductError>>(result.Value).Error;
        Assert.Equal("ProductCode", Assert.IsType<ValidationError>(error.Value).FieldName);
    }

    // ---- 見積もり（クエリのワークフロー） ----

    private static QuotePriceWorkflow CreateQuotePrice(params Product[] products) =>
        QuotePriceImplementation.Create(findProduct: code => products.FirstOrDefault(p => p.Code == code));

    [Fact]
    public void 小計が1000以上なら5パーセント引き()
    {
        var quotePrice = CreateQuotePrice(CreateProduct("W1234", 10m, published: true));

        var result = quotePrice(new QuotePriceQuery(Shopper, [new UnvalidatedQuoteLine("W1234", 100)]));

        var quote = Assert.IsType<Ok<PriceQuote>>(result.Value).Value;
        Assert.Equal(1000m, quote.Subtotal.Value);
        Assert.Equal(50m, quote.Discount.Value);
        Assert.Equal(950m, quote.Total.Value);
    }

    [Fact]
    public void 顧客には非公開の製品は見つからない扱いになる()
    {
        var quotePrice = CreateQuotePrice(CreateProduct("G999", 50m, published: false));

        var result = quotePrice(new QuotePriceQuery(Shopper, [new UnvalidatedQuoteLine("G999", 1)]));

        var error = Assert.IsType<Err<QuotePriceError>>(result.Value).Error;
        Assert.IsType<ProductNotFound>(error.Value);
    }

    [Fact]
    public void カタログ管理者は非公開の製品も見積もれる()
    {
        var quotePrice = CreateQuotePrice(CreateProduct("G999", 50m, published: false));

        var result = quotePrice(new QuotePriceQuery(Admin, [new UnvalidatedQuoteLine("G999", 2)]));

        Assert.Equal(100m, Assert.IsType<Ok<PriceQuote>>(result.Value).Value.Total.Value);
    }

    [Fact]
    public void 見積もる製品が空なら検証エラー()
    {
        var result = CreateQuotePrice()(new QuotePriceQuery(Shopper, []));

        var error = Assert.IsType<Err<QuotePriceError>>(result.Value).Error;
        Assert.Equal("Lines", Assert.IsType<ValidationError>(error.Value).FieldName);
    }
}
