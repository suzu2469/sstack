namespace Catalog.Contracts;

// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのプロジェクトだけを参照し、カタログの内部（Domain、Infrastructure）には依存しない。

public sealed record ProductSummary(string ProductCode, string Name, decimal UnitPrice);

/// <summary>他のコンテキストに公開する問い合わせ</summary>
public interface ICatalogQueries
{
    /// <summary>注文できる（公開中の）製品を探す。非公開の製品や存在しない製品は null</summary>
    ProductSummary? FindOrderableByCode(string productCode);
}
