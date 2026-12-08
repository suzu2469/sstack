using Catalog.Domain.Common;
using Catalog.Domain.Queries;
using Catalog.Domain.QuotePrice;
using Catalog.Domain.RegisterProduct;
using Catalog.Infrastructure;
using SharedKernel;

namespace OrderTaking.Tests;

// カタログのワークフローとポリシーのテスト。依存はラムダで渡す。
// テストの名前の後ろは、docs/workflows/register-product.qnt と quote-price.qnt の同じ場合のシナリオ（run）。
public class CatalogTests
{
    private static readonly Actor Admin = new CatalogAdmin(UserId.Create("UserId", "admin-1").ValueOrThrow());
    private static readonly Actor Shopper = new Customer(UserId.Create("UserId", "user-1").ValueOrThrow());

    private static Product CreateProduct(string code, decimal unitPrice, bool published, string? name = null) =>
        new(
            CatalogProductCode.Create("ProductCode", code).ValueOrThrow(),
            ProductName.Create("Name", name ?? $"製品 {code}").ValueOrThrow(),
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

    // ---- 薄いクエリ ----

    [Fact]
    public void 一覧には操作している人が見てよい製品だけが出る()
    {
        var products = new[] { CreateProduct("W1234", 10m, published: true), CreateProduct("G999", 50m, published: false) };
        var listVisible = ProductQueries.ListVisible(() => products);

        Assert.Equal(new[] { "W1234" }, listVisible(Shopper).Select(p => p.Code.Value));
        Assert.Equal(new[] { "W1234", "G999" }, listVisible(Admin).Select(p => p.Code.Value));
    }

    [Fact]
    public void 非公開の製品は顧客には見つからない扱いになる()
    {
        var hidden = CreateProduct("G999", 50m, published: false);
        var findVisible = ProductQueries.FindVisible(code => code == hidden.Code ? hidden : null);

        Assert.Null(findVisible(Shopper, hidden.Code));
        Assert.NotNull(findVisible(Admin, hidden.Code));
    }

    // ---- 製品の登録（コマンドのワークフロー） ----

    /// <summary>
    /// saved は保存先の代わり（製品コードがまだなければ追加し、あれば ProductCodeTaken）。
    /// productCodeExists を省くと、ステップ3の確認も保存先を見て答える
    /// </summary>
    private static RegisterProductWorkflow CreateRegisterProduct(
        Dictionary<CatalogProductCode, Product> saved, ProductCodeExists? productCodeExists = null) =>
        RegisterProductImplementation.Create(
            productCodeExists: productCodeExists ?? (code => saved.ContainsKey(code)),
            saveProduct: product => Task.FromResult<SaveProductResult>(
                saved.TryAdd(product.Code, product) ? new ProductAdded() : new ProductCodeTaken()));

    private static readonly UnvalidatedProduct NewProduct = new("W9999", "新しいウィジェット", 12m, Publish: false);

    /// <summary>同じ製品コードで中身が違う製品</summary>
    private static readonly UnvalidatedProduct SameCodeProduct = NewProduct with { Name = "別のウィジェット", Publish = true };

    private static RegisterProductCommand Command(Actor actor, UnvalidatedProduct? product = null) =>
        new(actor, product ?? NewProduct);

    private static RegisterProductError ErrorOf(Result<ProductRegistered, RegisterProductError> result) =>
        Assert.IsType<Err<RegisterProductError>>(result.Value).Error;

    [Fact]
    public async Task カタログ管理者なら登録でき_製品が保存されてイベントが返る_catalogAdminRegistersProduct()
    {
        var saved = new Dictionary<CatalogProductCode, Product>();

        var result = await CreateRegisterProduct(saved)(Command(Admin));

        var registered = Assert.IsType<Ok<ProductRegistered>>(result.Value).Value;
        Assert.Equal("W9999", registered.Product.Code.Value);
        Assert.Equal("新しいウィジェット", registered.Product.Name.Value);
        Assert.Equal(12m, registered.Product.UnitPrice.Value);
        Assert.IsType<Hidden>(registered.Product.Visibility.Value);
        Assert.Equal(registered.Product, Assert.Single(saved).Value);
    }

    [Fact]
    public async Task 公開するなら公開中で登録する_publishedProductIsRegisteredAsPublished()
    {
        var result = await CreateRegisterProduct([])(Command(Admin, NewProduct with { Publish = true }));

        Assert.IsType<Published>(Assert.IsType<Ok<ProductRegistered>>(result.Value).Value.Product.Visibility.Value);
    }

    [Fact]
    public async Task 顧客は登録できず_何も保存されない_customerIsNotAuthorized()
    {
        var saved = new Dictionary<CatalogProductCode, Product>();

        var result = await CreateRegisterProduct(saved)(Command(Shopper));

        Assert.IsType<NotAuthorized>(ErrorOf(result).Value);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 匿名なら入力が正しくなくても権限がないで終わる_anonymousWithMalformedInputIsNotAuthorized()
    {
        var result = await CreateRegisterProduct([])(Command(new Anonymous(), NewProduct with { ProductCode = "X1" }));

        Assert.IsType<NotAuthorized>(ErrorOf(result).Value);
    }

    [Fact]
    public async Task 製品コードの形式が不正なら検証エラーで_何も保存しない_malformedProductCodeIsValidationError()
    {
        var saved = new Dictionary<CatalogProductCode, Product>();

        var result = await CreateRegisterProduct(saved)(Command(Admin, NewProduct with { ProductCode = "X1" }));

        Assert.Equal("ProductCode", Assert.IsType<ValidationError>(ErrorOf(result).Value).FieldName);
        Assert.Empty(saved);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task 製品名が空か100文字を超えたら検証エラー_malformedNameIsValidationError(int length)
    {
        var result = await CreateRegisterProduct([])(Command(Admin, NewProduct with { Name = new string('あ', length) }));

        Assert.Equal("Name", Assert.IsType<ValidationError>(ErrorOf(result).Value).FieldName);
    }

    [Fact]
    public async Task 単価が1000を超えたら検証エラー_unitPriceOverLimitIsValidationError()
    {
        var result = await CreateRegisterProduct([])(Command(Admin, NewProduct with { UnitPrice = 1000.01m }));

        Assert.Equal("UnitPrice", Assert.IsType<ValidationError>(ErrorOf(result).Value).FieldName);
    }

    [Fact]
    public async Task 登録済みの製品コードはステップ3で登録済みになり_前の製品はそのまま_duplicateProductCodeIsRejected()
    {
        var saved = new Dictionary<CatalogProductCode, Product>();
        var registerProduct = CreateRegisterProduct(saved);
        var first = Assert.IsType<Ok<ProductRegistered>>((await registerProduct(Command(Admin))).Value).Value.Product;

        var result = await registerProduct(Command(Admin, SameCodeProduct));

        Assert.IsType<DuplicateProductCode>(ErrorOf(result).Value);
        Assert.Equal(first, Assert.Single(saved).Value);
    }

    [Fact]
    public async Task ステップ3の後に同じ製品コードが先に保存されていたら_登録済みで終わり上書きもイベントもない_lostRaceAtSaveIsDuplicate()
    {
        // 同時に進んだ別の登録が、ステップ3の確認の後に同じ製品コードを先に保存した
        var earlier = CreateProduct("W9999", 12m, published: false, name: "新しいウィジェット");
        var saved = new Dictionary<CatalogProductCode, Product> { [earlier.Code] = earlier };
        var registerProduct = CreateRegisterProduct(saved, productCodeExists: _ => false);

        var result = await registerProduct(Command(Admin, SameCodeProduct));

        Assert.IsType<DuplicateProductCode>(ErrorOf(result).Value); // ProductRegistered は返らない
        Assert.Equal(earlier, Assert.Single(saved).Value);           // 先の製品は上書きされない
    }

    [Fact]
    public async Task 保存先は登録済みの製品コードを上書きしない_同時に2つの登録がステップ3を通っても保存できるのは先の1つだけ()
    {
        // 実際の保存先（Infrastructure の ProductStore）を使う。ステップ3はどちらも「まだない」と答えた場合
        var storage = new ProductStorage(new ProductStore());
        var registerProduct = RegisterProductImplementation.Create(
            productCodeExists: _ => false, saveProduct: storage.AddIfAbsentAsync);

        var first = await registerProduct(Command(Admin));
        var second = await registerProduct(Command(Admin, SameCodeProduct));

        var registered = Assert.IsType<Ok<ProductRegistered>>(first.Value).Value;
        Assert.IsType<DuplicateProductCode>(ErrorOf(second).Value);
        var stored = storage.Load(registered.Product.Code);
        Assert.NotNull(stored);
        Assert.Equal("新しいウィジェット", stored.Name.Value); // 後の登録（別のウィジェット、公開）で上書きされていない
        Assert.IsType<Hidden>(stored.Visibility.Value);
    }

    // ---- 見積もり（クエリのワークフロー） ----

    // quote-price.qnt の CATALOG と同じ製品（単価は 0.01 単位ではなく、そのままの金額）
    private static readonly Product[] Catalog =
    [
        CreateProduct("W1234", 10m, published: true, name: "ウィジェット（小）"),
        CreateProduct("W5678", 25m, published: true, name: "ウィジェット（大）"),
        CreateProduct("G123", 3.5m, published: true, name: "ギズモ"),
        CreateProduct("G999", 50m, published: false, name: "ギズモ（発売前）"),
    ];

    private static QuotePriceWorkflow CreateQuotePrice(params Product[] products) =>
        QuotePriceImplementation.Create(findProduct: code => products.FirstOrDefault(p => p.Code == code));

    private static Result<PriceQuote, QuotePriceError> Quote(params UnvalidatedQuoteLine[] lines) =>
        CreateQuotePrice(Catalog)(new QuotePriceQuery(lines));

    private static PriceQuote QuoteOf(Result<PriceQuote, QuotePriceError> result) =>
        Assert.IsType<Ok<PriceQuote>>(result.Value).Value;

    private static object? ErrorOf(Result<PriceQuote, QuotePriceError> result) =>
        Assert.IsType<Err<QuotePriceError>>(result.Value).Error.Value;

    [Fact]
    public void 小計が1000以上なら5パーセント引き_discountFromThreshold()
    {
        var quote = QuoteOf(Quote(new UnvalidatedQuoteLine("W1234", 100)));

        var line = Assert.Single(quote.Lines);
        Assert.Equal(("W1234", "ウィジェット（小）", 100, 1000m),
            (line.ProductCode.Value, line.Name.Value, line.Quantity.Value, line.LineTotal.Value));
        Assert.Equal((1000m, 50m, 950m), (quote.Subtotal.Value, quote.Discount.Value, quote.Total.Value));
    }

    [Fact]
    public void 小計が1000未満なら割引はない_noDiscountBelowThreshold()
    {
        var quote = QuoteOf(Quote(new UnvalidatedQuoteLine("W1234", 99)));

        Assert.Equal((990m, 0m, 990m), (quote.Subtotal.Value, quote.Discount.Value, quote.Total.Value));
    }

    [Fact]
    public void 割引の0_01未満は切り捨てる_1004_50の5パーセントは50_22_discountIsRoundedDown()
    {
        // 3.50 × 287 = 1004.50 → 5% は 50.225 → 50.22（四捨五入なら 50.23）
        var quote = QuoteOf(Quote(new UnvalidatedQuoteLine("G123", 287)));

        Assert.Equal((1004.50m, 50.22m, 954.28m), (quote.Subtotal.Value, quote.Discount.Value, quote.Total.Value));
    }

    [Fact]
    public void 文書の例_小計1234_56の割引は61_72で合計は1172_84_documentRoundingExample()
    {
        // 単価の上限は 1000 なので、617.28 × 2 で小計 1234.56 を作る。5% は 61.728 → 61.72（四捨五入なら 61.73）
        var quotePrice = CreateQuotePrice(CreateProduct("W4321", 617.28m, published: true));

        var quote = QuoteOf(quotePrice(new QuotePriceQuery([new UnvalidatedQuoteLine("W4321", 2)])));

        Assert.Equal((1234.56m, 61.72m, 1172.84m), (quote.Subtotal.Value, quote.Discount.Value, quote.Total.Value));
    }

    [Fact]
    public void 見積もる明細が空なら検証エラー_emptyLinesIsValidationError()
    {
        var result = Quote();

        Assert.Equal("Lines", Assert.IsType<ValidationError>(ErrorOf(result)).FieldName);
    }

    [Fact]
    public void 製品コードの形式が正しくなければ検証エラー_malformedProductCodeIsValidationError()
    {
        var result = Quote(new UnvalidatedQuoteLine("X1", 1));

        Assert.Equal("ProductCode", Assert.IsType<ValidationError>(ErrorOf(result)).FieldName);
    }

    [Fact]
    public void 数量が1から10000の範囲外なら検証エラー_quantityOutOfRangeIsValidationError()
    {
        var result = Quote(new UnvalidatedQuoteLine("W1234", 10001));

        Assert.Equal("Quantity", Assert.IsType<ValidationError>(ErrorOf(result)).FieldName);
    }

    [Fact]
    public void カタログにない製品は見つからない_unknownProductIsNotFound()
    {
        var result = Quote(new UnvalidatedQuoteLine("W0001", 1));

        Assert.Equal(new ProductNotFound("W0001"), ErrorOf(result));
    }

    [Fact]
    public void 非公開の製品は誰が頼んでもカタログ管理者でも見つからない_ない製品と同じ答え_hiddenProductIsNotFound()
    {
        // 見積もりの入力には操作している人（Actor）がないので、カタログ管理者が頼んでも同じ答えになる
        var result = Quote(new UnvalidatedQuoteLine("G999", 1));
        var withoutHidden = CreateQuotePrice(Catalog.Where(p => p.Code.Value != "G999").ToArray())(
            new QuotePriceQuery([new UnvalidatedQuoteLine("G999", 1)]));

        Assert.Equal(new ProductNotFound("G999"), ErrorOf(result));
        Assert.Equal(ErrorOf(withoutHidden), ErrorOf(result)); // 非公開の製品があることを漏らさない
    }

    [Fact]
    public void 公開中の製品と一緒でも_非公開の製品が1つあれば見積もりは出さない_hiddenProductAmongPublishedIsNotFound()
    {
        var result = Quote(new UnvalidatedQuoteLine("W1234", 1), new UnvalidatedQuoteLine("G999", 1));

        Assert.Equal(new ProductNotFound("G999"), ErrorOf(result));
    }
}
