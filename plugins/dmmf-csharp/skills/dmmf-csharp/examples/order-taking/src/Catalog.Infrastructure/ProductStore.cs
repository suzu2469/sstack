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

    /// <summary>
    /// 製品コードがまだ登録されていないときだけ追加する。追加したら true、登録済みなら何も変えずに false（上書きしない）。
    /// 確認と追加を1回の呼び出し（ConcurrentDictionary.TryAdd）で行うので、同時に2つの登録が来ても、追加できるのは1つだけ。
    /// 本番の DB では、製品コードを主キー（一意制約）にして INSERT し、一意制約の違反を false として返す。
    /// 「あるか確かめてから書く」の2回の呼び出しに分けない（間に別の登録が入れる）。
    /// </summary>
    public bool TryAdd(ProductRecord product) => products.TryAdd(product.ProductCode, product);
}
