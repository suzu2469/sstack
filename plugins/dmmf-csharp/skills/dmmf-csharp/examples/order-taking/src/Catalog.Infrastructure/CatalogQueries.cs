using Catalog.Contracts;
using Catalog.Domain.Common;
using Catalog.Domain.Queries;
using SharedKernel;

namespace Catalog.Infrastructure;

/// <summary>
/// 他のコンテキストに公開する問い合わせ（Contracts の ICatalogQueries）の実装。
/// 何を返すか（注文できる製品だけ）はドメインの FindOrderableProduct が決め、ここでは契約の形との変換だけを行う（ルール8・12）。
/// </summary>
internal sealed class CatalogQueries(FindOrderableProduct findOrderable) : ICatalogQueries
{
    public ProductSummary? FindOrderableByCode(string productCode) =>
        CatalogProductCode.Create("ProductCode", productCode) is Ok<CatalogProductCode> code // 形式が不正な製品コードの製品は存在しない
        && findOrderable(code.Value) is { } product
            ? ProductMapping.ToSummary(product)
            : null;
}
