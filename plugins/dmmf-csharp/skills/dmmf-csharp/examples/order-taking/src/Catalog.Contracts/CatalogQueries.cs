namespace Catalog.Contracts;

// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのプロジェクトだけを参照し、カタログの内部（Domain、Infrastructure）には依存しない。

public sealed record ProductSummary(string ProductCode, string Name, decimal UnitPrice);

public interface ICatalogQueries
{
    ProductSummary? FindByCode(string productCode);

    IReadOnlyList<ProductSummary> List();
}
