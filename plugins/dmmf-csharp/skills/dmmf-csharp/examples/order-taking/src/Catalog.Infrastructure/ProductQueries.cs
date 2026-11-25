using Catalog.Contracts;

namespace Catalog.Infrastructure;

/// <summary>
/// 読み取り（クエリ）。Contracts の ICatalogQueries の実装。
/// 業務ルールも状態の変化もないので、ワークフローにせず、保存データから直接返す（ルール11）。
/// </summary>
internal sealed class ProductQueries(ProductStore store) : ICatalogQueries
{
    public ProductSummary? FindByCode(string productCode) => store.Find(productCode);

    public IReadOnlyList<ProductSummary> List() => store.All();
}
