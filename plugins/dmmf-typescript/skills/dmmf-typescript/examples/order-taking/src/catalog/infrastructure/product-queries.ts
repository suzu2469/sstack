import type { CatalogQueries, ProductSummary } from "../contracts";
import type { ProductStore } from "./product-store";

// 読み取り（クエリ）。Contracts の CatalogQueries の実装。
// 業務ルールも状態の変化もないので、ワークフローにせず、保存データから直接返す（ルール11）。

export const findByCode =
  (store: ProductStore) =>
  (productCode: string): ProductSummary | undefined =>
    store.find(productCode);

export const listAll = (store: ProductStore) => (): readonly ProductSummary[] => store.all();

/** 他のコンテキストに渡す、Contracts の形の問い合わせ */
export const createCatalogQueries = (store: ProductStore): CatalogQueries => ({
  findByCode: findByCode(store),
  listAll: listAll(store),
});
