using System.Collections.Concurrent;
using Catalog.Contracts;

namespace Catalog.Infrastructure;

/// <summary>
/// 保存先（本番では DbContext）。
/// カタログは単純な CRUD なので、ドメイン型を作らずに保存データをそのまま扱う。
/// </summary>
public sealed class ProductStore
{
    private readonly ConcurrentDictionary<string, ProductSummary> products = new(
        new[]
        {
            new ProductSummary("W1234", "ウィジェット（小）", 10m),
            new ProductSummary("W5678", "ウィジェット（大）", 25m),
            new ProductSummary("G123", "ギズモ", 3.5m),
        }.ToDictionary(p => p.ProductCode));

    internal ProductSummary? Find(string productCode) =>
        products.TryGetValue(productCode, out var product) ? product : null;

    internal IReadOnlyList<ProductSummary> All() =>
        products.Values.OrderBy(p => p.ProductCode).ToList();

    internal void Save(ProductSummary product) => products[product.ProductCode] = product;
}
