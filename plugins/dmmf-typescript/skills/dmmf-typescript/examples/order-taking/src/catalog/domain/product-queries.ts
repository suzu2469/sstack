import type { Actor, Product } from "./common/catalog-types";
import { ProductAccessPolicy } from "./common/product-access-policy";
import type { CatalogProductCode } from "./common/simple-types";

// 薄いクエリ（ルール11）。
// 検証も計算もなく「読み込んで、見てよいものに絞り込む」だけなので、ワークフローのようにファイルは分けない。
// それでも「何を返すか」はアプリケーションの振る舞いなので domain に置き、infrastructure には読み込みの実装だけを書く。
// 見てよいかの判定は必ずポリシーを通す。ポリシーを通さずにデータを返す入口を作らないよう、画面向けの関数は必ず Actor を受け取る。

// ---- 依存（読み込み） ----
export type LoadProducts = () => readonly Product[];
export type LoadProduct = (productCode: CatalogProductCode) => Product | undefined;

/** 画面向け: 操作している人が見てよい製品の一覧 */
export const listVisibleProducts =
  (loadProducts: LoadProducts) =>
  (actor: Actor): readonly Product[] =>
    loadProducts().filter((product) => ProductAccessPolicy.canView(actor, product.visibility));

/** 画面向け: 操作している人が見てよければ、その製品 */
export const findVisibleProduct =
  (loadProduct: LoadProduct) =>
  (actor: Actor, productCode: CatalogProductCode): Product | undefined => {
    const product = loadProduct(productCode);
    return product !== undefined && ProductAccessPolicy.canView(actor, product.visibility) ? product : undefined;
  };

/** 他のコンテキスト向け（contracts の CatalogQueries）: 注文できる製品だけ */
export const findOrderableProduct =
  (loadProduct: LoadProduct) =>
  (productCode: CatalogProductCode): Product | undefined => {
    const product = loadProduct(productCode);
    return product !== undefined && ProductAccessPolicy.isOrderable(product.visibility) ? product : undefined;
  };
