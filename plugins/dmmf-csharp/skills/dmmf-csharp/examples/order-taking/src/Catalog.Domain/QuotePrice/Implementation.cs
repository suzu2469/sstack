using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.QuotePrice;

// EnsureNotEmpty → 各行を PriceLine（検証・見てよいか・行の金額） → CreateQuote（割引）
public static class QuotePriceImplementation
{
    // 業務ルール: 小計が 1000 以上なら 5% 引き
    private const decimal DiscountThreshold = 1000m;
    private const int DiscountPercent = 5;

    public static QuotePriceWorkflow Create(FindProduct findProduct) =>
        query =>
            from lines in EnsureNotEmpty(query.Lines)
            from quoteLines in lines.Traverse(line => PriceLine(findProduct, query.Actor, line))
            select CreateQuote(quoteLines);

    private static Result<IReadOnlyList<UnvalidatedQuoteLine>, QuotePriceError> EnsureNotEmpty(
        IReadOnlyList<UnvalidatedQuoteLine> lines) =>
        lines.Count > 0
            ? new Ok<IReadOnlyList<UnvalidatedQuoteLine>>(lines)
            : new Err<QuotePriceError>(new ValidationError("Lines", "見積もる製品を1つ以上指定してください"));

    private static Result<QuoteLine, QuotePriceError> PriceLine(
        FindProduct findProduct, Actor actor, UnvalidatedQuoteLine line) =>
        from code in CatalogProductCode.Create("ProductCode", line.ProductCode).MapError(e => (QuotePriceError)e)
        from quantity in QuoteQuantity.Create("Quantity", line.Quantity).MapError(e => (QuotePriceError)e)
        from product in FindVisibleProduct(findProduct, actor, code)
        select new QuoteLine(product.Code, product.Name, quantity, Money.LineTotal(product.UnitPrice, quantity));

    // 見てはいけない製品は「存在しない」と同じ扱いにする（存在そのものを漏らさない）
    private static Result<Product, QuotePriceError> FindVisibleProduct(
        FindProduct findProduct, Actor actor, CatalogProductCode code) =>
        findProduct(code) is { } product && ProductAccessPolicy.CanView(actor, product.Visibility)
            ? new Ok<Product>(product)
            : new Err<QuotePriceError>(new ProductNotFound(code.Value));

    private static PriceQuote CreateQuote(IReadOnlyList<QuoteLine> lines)
    {
        var subtotal = Money.Sum(lines.Select(l => l.LineTotal));
        var discount = subtotal.Value >= DiscountThreshold ? subtotal.Percent(DiscountPercent) : Money.Zero;
        return new PriceQuote(lines, subtotal, discount, subtotal.Minus(discount));
    }
}
