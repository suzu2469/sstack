import { Hono } from "hono";
import * as CatalogModule from "../catalog/infrastructure/catalog-module";
import * as OrderingModule from "../ordering/infrastructure/ordering-module";

// Host は各コンテキストを組み立ててエンドポイントを登録するだけにする（ルール14）。
// ロジックや依存の組み立てはここに書かず、各コンテキストの *-module.ts に置く。

export const createApp = (options: { readonly log: (message: string) => void } = { log: console.log }): Hono => {
  // 各コンテキストを組み立てる。他のコンテキストには Contracts の形（catalog.queries）だけを渡す
  const catalog = CatalogModule.compose();
  const ordering = OrderingModule.compose(catalog.queries, options);

  const app = new Hono();
  CatalogModule.mapEndpoints(catalog, app); // カタログ: 読み取りと単純な CRUD（ワークフローなし）
  OrderingModule.mapEndpoints(ordering, app); // 注文: ワークフロー
  return app;
};
