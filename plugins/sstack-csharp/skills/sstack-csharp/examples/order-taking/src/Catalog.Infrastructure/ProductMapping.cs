using Catalog.Contracts;
using Catalog.Domain.Common;
using Catalog.Domain.RegisterProduct;
using SharedKernel;

namespace Catalog.Infrastructure;

// 保存形式・公開契約とドメイン型の変換（ルール8）
internal static class ProductMapping
{
    public static ProductVisibility ToVisibility(ProductRecord record) =>
        record.IsPublished ? new Published() : new Hidden();

    // 保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー
    public static Product ToDomain(ProductRecord record) =>
        new(
            CatalogProductCode.Create("ProductCode", record.ProductCode).ValueOrThrow(),
            ProductName.Create("Name", record.Name).ValueOrThrow(),
            UnitPrice.Create("UnitPrice", record.UnitPrice).ValueOrThrow(),
            ToVisibility(record));

    public static ProductRecord ToRecord(Product product) =>
        new(product.Code.Value, product.Name.Value, product.UnitPrice.Value,
            ProductAccessPolicy.IsOrderable(product.Visibility));

    public static ProductSummary ToSummary(Product product) =>
        new(product.Code.Value, product.Name.Value, product.UnitPrice.Value);

    public static ProductRegisteredDto ToContract(ProductRegistered registered) =>
        new(registered.Product.Code.Value, registered.Product.Name.Value, registered.Product.UnitPrice.Value,
            ProductAccessPolicy.IsOrderable(registered.Product.Visibility));
}
