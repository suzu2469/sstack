using System.Collections.Concurrent;

namespace Catalog.Infrastructure;

/// <summary>保存形式（本番では DB のテーブル）。ドメイン型ではない</summary>
internal sealed record ProductRecord(string ProductCode, string Name, decimal UnitPrice, bool IsPublished);

/// <summary>保存先（本番では DbContext）</summary>
internal sealed class ProductStore
{
    private readonly ConcurrentDictionary<string, ProductRecord> products = new(
        new[]
        {
            new ProductRecord("W1234", "ウィジェット（小）", 10m, IsPublished: true),
            new ProductRecord("W5678", "ウィジェット（大）", 25m, IsPublished: true),
            new ProductRecord("G123", "ギズモ", 3.5m, IsPublished: true),
            new ProductRecord("G999", "ギズモ（発売前）", 50m, IsPublished: false),
        }.ToDictionary(p => p.ProductCode));

    public ProductRecord? Find(string productCode) =>
        products.TryGetValue(productCode, out var product) ? product : null;

    public IReadOnlyList<ProductRecord> All() =>
        products.Values.OrderBy(p => p.ProductCode).ToList();

    public void Save(ProductRecord product) => products[product.ProductCode] = product;
}
