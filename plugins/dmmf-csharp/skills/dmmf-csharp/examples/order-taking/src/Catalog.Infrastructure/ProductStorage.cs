using Catalog.Domain.Common;
using Catalog.Domain.RegisterProduct;

namespace Catalog.Infrastructure;

/// <summary>
/// ワークフローと薄いクエリの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
/// 読み込みは本と同じく同期のメソッドにしている。本番の DB なら Task を返す delegate にする。
/// </summary>
internal sealed class ProductStorage(ProductStore store)
{
    // LoadProducts に合うメソッド
    public IReadOnlyList<Product> LoadAll() => store.All().Select(ProductMapping.ToDomain).ToList();

    // LoadProduct / FindProduct に合うメソッド
    public Product? Load(CatalogProductCode productCode) =>
        store.Find(productCode.Value) is { } record ? ProductMapping.ToDomain(record) : null;

    // ProductCodeExists に合うメソッド
    public bool Exists(CatalogProductCode productCode) => store.Find(productCode.Value) is not null;

    // SaveProduct に合うメソッド: 製品コードがまだ登録されていないときだけ追加する（上書きしない）
    public Task<SaveProductResult> AddIfAbsentAsync(Product product) =>
        Task.FromResult<SaveProductResult>(
            store.TryAdd(ProductMapping.ToRecord(product)) ? new ProductAdded() : new ProductCodeTaken());
}
