import type { Hono } from "hono";
import type { CatalogQueries } from "../contracts";
import { quotePrice, type QuotePriceWorkflow } from "../domain/quote-price";
import { registerProduct, type RegisterProductWorkflow } from "../domain/register-product";
import { CatalogProductCode } from "../domain/common/simple-types";
import { actorFrom } from "./actor-resolver";
import {
  fromQuote,
  fromQuoteError,
  fromRegisterError,
  QuoteRequest,
  RegisterProductRequest,
  toUnvalidatedLines,
  toUnvalidatedProduct,
} from "./catalog-http-dtos";
import { toContract, toDomain, toRecord } from "./product-mapping";
import { createCatalogQueries, findFor, listFor } from "./product-queries";
import { ProductStore } from "./product-store";

// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** カタログ コンテキストを組み立てた結果 */
export type CatalogServices = {
  readonly store: ProductStore;
  /** 他のコンテキストにはこれ（contracts の形）だけを渡す */
  readonly queries: CatalogQueries;
  readonly registerProduct: RegisterProductWorkflow;
  readonly quotePrice: QuotePriceWorkflow;
};

/** 合成ルート（ルール7）: ワークフローに依存（I/O）を渡して組み立てる */
export const compose = (): CatalogServices => {
  const store = new ProductStore(); // 本番では DB 接続
  return {
    store,
    queries: createCatalogQueries(store),
    registerProduct: registerProduct((code) => store.find(CatalogProductCode.value(code)) !== undefined),
    quotePrice: quotePrice((code) => {
      const record = store.find(CatalogProductCode.value(code));
      return record === undefined ? undefined : toDomain(record);
    }),
  };
};

const invalidRequest = { code: "InvalidRequest", message: "リクエストの形式が正しくありません", fieldName: null };

export const mapEndpoints = (catalog: CatalogServices, app: Hono): Hono => {
  // 薄いクエリ: ワークフローにせず直接返す。ただし Actor を渡してポリシーを必ず通す
  app.get("/products", (c) => c.json(listFor(catalog.store)(actorFrom((name) => c.req.header(name)))));

  app.get("/products/:code", (c) => {
    const product = findFor(catalog.store)(actorFrom((name) => c.req.header(name)), c.req.param("code"));
    return product === undefined ? c.notFound() : c.json(product);
  });

  // コマンドのワークフロー: 読み込み → 純粋な処理 → 書き込み
  app.post("/products", async (c) => {
    const body = RegisterProductRequest.safeParse(await c.req.json().catch(() => undefined));
    if (!body.success) return c.json(invalidRequest, 400);

    const result = catalog.registerProduct({
      actor: actorFrom((name) => c.req.header(name)),
      product: toUnvalidatedProduct(body.data),
    });
    if (!result.ok) {
      const { status, body: error } = fromRegisterError(result.error);
      return c.json(error, status);
    }

    // 保存はワークフローの外（infrastructure）で、ワークフローが返したイベントを受けて行う
    catalog.store.save(toRecord(result.value.product));
    return c.json(toContract(result.value), 201);
  });

  // クエリのワークフロー: 状態は変えないが、検証・可視性・割引のルールがある
  app.post("/products/quote", async (c) => {
    const body = QuoteRequest.safeParse(await c.req.json().catch(() => undefined));
    if (!body.success) return c.json(invalidRequest, 400);

    const result = catalog.quotePrice({
      actor: actorFrom((name) => c.req.header(name)),
      lines: toUnvalidatedLines(body.data),
    });
    if (!result.ok) {
      const { status, body: error } = fromQuoteError(result.error);
      return c.json(error, status);
    }
    return c.json(fromQuote(result.value));
  });

  return app;
};
