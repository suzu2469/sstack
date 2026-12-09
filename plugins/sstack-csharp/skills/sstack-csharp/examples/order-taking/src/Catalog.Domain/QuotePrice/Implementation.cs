using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.QuotePrice;

// EnsureNotEmpty → 各行を PriceLine（検証・見積もれる製品か・行の金額） → CreateQuote（割引）
public static class QuotePriceImplementation
{
    // 業務ルール: 小計が 1000 以上なら 5% 引き（0.01 未満は切り捨て）
    private const decimal DiscountThreshold = 1000m;
    private const int DiscountPercent = 5;

    public static QuotePriceWorkflow Create(FindProduct findProduct) =>
        query =>
            from lines in EnsureNotEmpty(query.Lines)
            from quoteLines in lines.Traverse(line => PriceLine(findProduct, line))
            select CreateQuote(quoteLines);

    // ステップ1: 明細が1つ以上あるかを確かめる
    private static Result<NonEmptyList<UnvalidatedQuoteLine>, QuotePriceError> EnsureNotEmpty(
        IReadOnlyList<UnvalidatedQuoteLine> lines) =>
        NonEmptyList.Create("Lines", lines).MapError(e => (QuotePriceError)e);

    // ステップ2（明細ごと）: 製品コード → 数量を検証し、見積もれる製品を読み込み、明細金額 = 単価 × 数量
    private static Result<QuoteLine, QuotePriceError> PriceLine(FindProduct findProduct, UnvalidatedQuoteLine line) =>
        from code in CatalogProductCode.Create("ProductCode", line.ProductCode).MapError(e => (QuotePriceError)e)
        from quantity in QuoteQuantity.Create("Quantity", line.Quantity).MapError(e => (QuotePriceError)e)
        from product in FindOrderableProduct(findProduct, code)
        select new QuoteLine(product.Code, product.Name, quantity, Money.LineTotal(product.UnitPrice, quantity));

    // 見積もれるのは、公開中の製品（注文できる製品）だけ。誰が頼んでも同じで、カタログ管理者でも非公開の製品は見積もれない。
    // 非公開の製品は、ない製品と同じ「見つからない」にする（非公開の製品があることを漏らさない）
    private static Result<Product, QuotePriceError> FindOrderableProduct(FindProduct findProduct, CatalogProductCode code) =>
        findProduct(code) is { } product && ProductAccessPolicy.IsOrderable(product.Visibility)
            ? new Ok<Product>(product)
            : new Err<QuotePriceError>(new ProductNotFound(code.Value));

    // ステップ3: 見積もりを作る。小計が1000以上なら、割引 = 小計の5%（0.01 未満は切り捨て）。合計 = 小計 − 割引
    private static PriceQuote CreateQuote(NonEmptyList<QuoteLine> lines)
    {
        var subtotal = Money.Sum(lines.Select(l => l.LineTotal));
        var discount = subtotal.Value >= DiscountThreshold ? subtotal.PercentRoundedDown(DiscountPercent) : Money.Zero;
        return new PriceQuote(lines, subtotal, discount, subtotal.Minus(discount));
    }
}
