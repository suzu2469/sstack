import type { CatalogQueries } from "../contracts";
import type { Actor } from "../domain/common/catalog-types";
import { ProductAccessPolicy } from "../domain/common/product-access-policy";
import { toSummary, toVisibility } from "./product-mapping";
import type { ProductRecord, ProductStore } from "./product-store";

// 薄いクエリ（ルール11）。
// 検証も計算もなく「見てよいものを絞り込んで返す」だけなので、ワークフローにせず保存データから直接 DTO を返す。
// ただし、見てよいかの判定は必ずドメインのポリシー（ProductAccessPolicy）を通す。
// ポリシーを通さずにデータを返す入口を作らないよう、画面向けの関数は必ず Actor を受け取る。

/** 画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない） */
export type ProductListItemDto = ProductRecord;

const canView = (actor: Actor) => (record: ProductRecord) => ProductAccessPolicy.canView(actor, toVisibility(record));

/** 画面向け: 操作している人が見てよい製品だけ */
export const listFor =
  (store: ProductStore) =>
  (actor: Actor): readonly ProductListItemDto[] =>
    store.all().filter(canView(actor));

export const findFor =
  (store: ProductStore) =>
  (actor: Actor, productCode: string): ProductListItemDto | undefined => {
    const record = store.find(productCode);
    return record !== undefined && canView(actor)(record) ? record : undefined;
  };

/** 他のコンテキスト向け（contracts）: 注文できる製品だけ */
export const createCatalogQueries = (store: ProductStore): CatalogQueries => ({
  findOrderableByCode: (productCode) => {
    const record = store.find(productCode);
    return record !== undefined && ProductAccessPolicy.isOrderable(toVisibility(record)) ? toSummary(record) : undefined;
  },
});
