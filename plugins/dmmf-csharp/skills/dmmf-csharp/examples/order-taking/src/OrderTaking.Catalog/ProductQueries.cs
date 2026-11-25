namespace OrderTaking.Catalog;

/// <summary>
/// 読み取り（クエリ）。
/// 業務ルールも状態の変化もないので、ワークフローにせず、保存データから直接返す。
/// </summary>
public sealed class ProductQueries(ProductStore store)
{
    public ProductSummary? FindByCode(string productCode) => store.Find(productCode);

    public IReadOnlyList<ProductSummary> List() => store.All();
}
