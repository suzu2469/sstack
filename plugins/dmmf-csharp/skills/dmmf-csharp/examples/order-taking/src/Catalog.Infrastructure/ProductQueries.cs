using Catalog.Contracts;
using Catalog.Domain.Common;

namespace Catalog.Infrastructure;

/// <summary>画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない）</summary>
public sealed record ProductListItemDto(string ProductCode, string Name, decimal UnitPrice, bool IsPublished);

/// <summary>
/// 薄いクエリ（ルール11）。
/// 検証も計算もなく「見てよいものを絞り込んで返す」だけなので、ワークフローにせず保存データから直接 DTO を返す。
/// ただし、見てよいかの判定は必ずドメインのポリシー（ProductAccessPolicy）を通す。
/// ポリシーを通さずにデータを返す入口を作らないよう、画面向けのメソッドは必ず Actor を受け取る。
/// </summary>
internal sealed class ProductQueries(ProductStore store) : ICatalogQueries
{
    // 他のコンテキスト向け（Contracts）: 注文できる製品だけ
    public ProductSummary? FindOrderableByCode(string productCode) =>
        store.Find(productCode) is { } record && ProductAccessPolicy.IsOrderable(ProductMapping.ToVisibility(record))
            ? ProductMapping.ToSummary(record)
            : null;

    // 画面向け: 操作している人が見てよい製品だけ
    public IReadOnlyList<ProductListItemDto> ListFor(Actor actor) =>
        store.All()
            .Where(record => ProductAccessPolicy.CanView(actor, ProductMapping.ToVisibility(record)))
            .Select(ToListItem)
            .ToList();

    public ProductListItemDto? FindFor(Actor actor, string productCode) =>
        store.Find(productCode) is { } record && ProductAccessPolicy.CanView(actor, ProductMapping.ToVisibility(record))
            ? ToListItem(record)
            : null;

    private static ProductListItemDto ToListItem(ProductRecord record) =>
        new(record.ProductCode, record.Name, record.UnitPrice, record.IsPublished);
}
