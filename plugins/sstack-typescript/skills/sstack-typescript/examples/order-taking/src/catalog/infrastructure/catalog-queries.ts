import type { CatalogQueries } from "../contracts";
import type { Product } from "../domain/common/catalog-types";
import { CatalogProductCode } from "../domain/common/simple-types";
import { toSummary } from "./product-mapping";

// 他のコンテキストに公開する問い合わせ（contracts の CatalogQueries）の実装。
// 何を返すか（注文できる製品だけ）はドメインの findOrderableProduct が決め、ここでは契約の形との変換だけを行う（ルール8・12）。

export const createCatalogQueries = (
  findOrderable: (productCode: CatalogProductCode) => Product | undefined,
): CatalogQueries => ({
  findOrderableByCode: (productCode) => {
    const code = CatalogProductCode.create("ProductCode", productCode);
    if (!code.ok) return undefined; // 形式が不正な製品コードの製品は存在しない
    const product = findOrderable(code.value);
    return product === undefined ? undefined : toSummary(product);
  },
});
