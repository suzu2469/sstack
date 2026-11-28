using Catalog.Domain.Common;
using Catalog.Domain.QuotePrice;
using Catalog.Domain.RegisterProduct;

namespace Catalog.Infrastructure;

// HTTP の入力・出力 DTO と、ドメイン型との変換（ルール8）。カタログの外には公開しない。

public sealed record RegisterProductRequest(string? ProductCode, string? Name, decimal UnitPrice, bool Publish)
{
    public UnvalidatedProduct ToUnvalidated() => new(ProductCode, Name, UnitPrice, Publish);
}

/// <summary>画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない）</summary>
public sealed record ProductListItemDto(string ProductCode, string Name, decimal UnitPrice, bool IsPublished)
{
    public static ProductListItemDto From(Product product) =>
        new(product.Code.Value, product.Name.Value, product.UnitPrice.Value, ProductAccessPolicy.IsOrderable(product.Visibility));
}

public sealed record QuoteLineRequest(string? ProductCode, decimal Quantity);

public sealed record QuoteRequest(IReadOnlyList<QuoteLineRequest>? Lines)
{
    public IReadOnlyList<UnvalidatedQuoteLine> ToUnvalidated() =>
        Lines?.Select(l => new UnvalidatedQuoteLine(l.ProductCode, l.Quantity)).ToList() ?? [];
}

public sealed record QuoteLineDto(string ProductCode, string Name, int Quantity, decimal LineTotal);

public sealed record PriceQuoteDto(IReadOnlyList<QuoteLineDto> Lines, decimal Subtotal, decimal Discount, decimal Total)
{
    public static PriceQuoteDto From(PriceQuote quote) => new(
        quote.Lines
            .Select(l => new QuoteLineDto(l.ProductCode.Value, l.Name.Value, l.Quantity.Value, l.LineTotal.Value))
            .ToList(),
        quote.Subtotal.Value,
        quote.Discount.Value,
        quote.Total.Value);
}

public sealed record CatalogErrorDto(string Code, string Message, string? FieldName);
