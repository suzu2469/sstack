import type { LoadProduct, LoadProducts } from "../domain/product-queries";
import { CatalogProductCode } from "../domain/common/simple-types";
import type { ProductCodeExists, SaveProduct } from "../domain/register-product";
import { toDomain, toRecord } from "./product-mapping";
import type { ProductStore } from "./product-store";

// ワークフローと薄いクエリの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
// 読み込みは本と同じく同期の関数にしている。本番の DB なら Promise を返す型にする。

export const loadProducts =
  (store: ProductStore): LoadProducts =>
  () =>
    store.all().map(toDomain);

export const loadProduct =
  (store: ProductStore): LoadProduct =>
  (productCode) => {
    const record = store.find(CatalogProductCode.value(productCode));
    return record === undefined ? undefined : toDomain(record);
  };

export const productCodeExists =
  (store: ProductStore): ProductCodeExists =>
  (productCode) =>
    store.find(CatalogProductCode.value(productCode)) !== undefined;

export const saveProduct =
  (store: ProductStore): SaveProduct =>
  (product) => {
    store.save(toRecord(product));
    return Promise.resolve();
  };
