import type { Hono } from "hono";
import type { CatalogQueries } from "../contracts";
import type { Actor, Product } from "../domain/common/catalog-types";
import { CatalogProductCode } from "../domain/common/simple-types";
import { findOrderableProduct, findVisibleProduct, listVisibleProducts } from "../domain/product-queries";
import { quotePrice, type QuotePriceWorkflow } from "../domain/quote-price";
import { registerProduct, type RegisterProductWorkflow } from "../domain/register-product";
import { actorFrom } from "./actor-resolver";
import { createCatalogQueries } from "./catalog-queries";
import {
  fromQuote,
  fromQuoteError,
  fromRegisterError,
  QuoteRequest,
  RegisterProductRequest,
  toUnvalidatedLines,
  toProductListItem,
  toUnvalidatedProduct,
} from "./catalog-http-dtos";
import { toContract } from "./product-mapping";
import { loadProduct, loadProducts, productCodeExists, saveProduct } from "./product-storage";
import { ProductStore } from "./product-store";

// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** カタログ コンテキストを組み立てた結果 */
export type CatalogServices = {
  readonly store: ProductStore;
  /** 他のコンテキストにはこれ（contracts の形）だけを渡す */
  readonly queries: CatalogQueries;
  readonly registerProduct: RegisterProductWorkflow;
  readonly quotePrice: QuotePriceWorkflow;
  /** 薄いクエリ（ドメインの関数に読み込みを渡したもの） */
  readonly listProducts: (actor: Actor) => readonly Product[];
  readonly findProduct: (actor: Actor, productCode: CatalogProductCode) => Product | undefined;
};

/** 合成ルート（ルール7）: ワークフローと薄いクエリに依存（I/O）を渡して組み立てる */
export const compose = (): CatalogServices => {
  const store = new ProductStore(); // 本番では DB 接続
  return {
    store,
    queries: createCatalogQueries(findOrderableProduct(loadProduct(store))),
    registerProduct: registerProduct({ productCodeExists: productCodeExists(store), saveProduct: saveProduct(store) }),
    quotePrice: quotePrice(loadProduct(store)),
    listProducts: listVisibleProducts(loadProducts(store)),
    findProduct: findVisibleProduct(loadProduct(store)),
  };
};

const invalidRequest = { code: "InvalidRequest", message: "リクエストの形式が正しくありません", fieldName: null };

// HTTP の入口でするのは、DTO の検証と変換・ワークフローやクエリの呼び出し・応答への変換だけ（ルール8）
export const mapEndpoints = (catalog: CatalogServices, app: Hono): Hono => {
  // 薄いクエリ: 見てよいものの絞り込みはドメインの関数が行う（ルール11）
  app.get("/products", (c) =>
    c.json(catalog.listProducts(actorFrom((name) => c.req.header(name))).map(toProductListItem)),
  );

  app.get("/products/:code", (c) => {
    const code = CatalogProductCode.create("ProductCode", c.req.param("code"));
    if (!code.ok) return c.notFound();
    const product = catalog.findProduct(actorFrom((name) => c.req.header(name)), code.value);
    return product === undefined ? c.notFound() : c.json(toProductListItem(product));
  });

  // コマンドのワークフロー: 読み込み → 判断 → 保存 までをワークフローが行う
  app.post("/products", async (c) => {
    const body = RegisterProductRequest.safeParse(await c.req.json().catch(() => undefined));
    if (!body.success) return c.json(invalidRequest, 400);

    const result = await catalog.registerProduct({
      actor: actorFrom((name) => c.req.header(name)),
      product: toUnvalidatedProduct(body.data),
    });
    if (!result.ok) {
      const { status, body: error } = fromRegisterError(result.error);
      return c.json(error, status);
    }
    return c.json(toContract(result.value), 201);
  });

  // クエリのワークフロー: 状態は変えないが、検証・見積もれる製品かの判定・割引のルールがある。
  // 見積もりは誰が頼んでも同じなので、操作している人は渡さない（非公開の製品は、カタログ管理者でも見つからない）
  app.post("/products/quote", async (c) => {
    const body = QuoteRequest.safeParse(await c.req.json().catch(() => undefined));
    if (!body.success) return c.json(invalidRequest, 400);

    const result = catalog.quotePrice({ lines: toUnvalidatedLines(body.data) });
    if (!result.ok) {
      const { status, body: error } = fromQuoteError(result.error);
      return c.json(error, status);
    }
    return c.json(fromQuote(result.value));
  });

  return app;
};
