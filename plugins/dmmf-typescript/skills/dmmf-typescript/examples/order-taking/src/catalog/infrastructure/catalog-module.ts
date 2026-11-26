import type { Hono } from "hono";
import type { CatalogQueries } from "../contracts";
import { upsert } from "./product-commands";
import { createCatalogQueries } from "./product-queries";
import { ProductStore } from "./product-store";

// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** カタログ コンテキストを組み立てた結果 */
export type CatalogServices = {
  readonly store: ProductStore;
  /** 他のコンテキストにはこれ（Contracts の形）だけを渡す */
  readonly queries: CatalogQueries;
};

export const compose = (): CatalogServices => {
  const store = new ProductStore(); // 本番では DB 接続
  return { store, queries: createCatalogQueries(store) };
};

/** 読み取りと単純な CRUD はワークフローにせず、エンドポイントから直接呼ぶ（ルール11） */
export const mapEndpoints = (catalog: CatalogServices, app: Hono): Hono => {
  app.get("/products", (c) => c.json(catalog.queries.listAll()));

  app.get("/products/:code", (c) => {
    const product = catalog.queries.findByCode(c.req.param("code"));
    return product === undefined ? c.notFound() : c.json(product);
  });

  app.put("/products", async (c) => {
    const result = upsert(catalog.store)(await c.req.json().catch(() => undefined));
    return result.ok ? c.body(null, 204) : c.json({ errors: result.error }, 400);
  });

  return app;
};
