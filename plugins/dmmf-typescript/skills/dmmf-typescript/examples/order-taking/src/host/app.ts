import { Hono } from "hono";
import * as CatalogModule from "../catalog/infrastructure/catalog-module";
import * as InventoryModule from "../inventory/infrastructure/inventory-module";
import type { MessageHandler, OutboxSource } from "../messaging/outbox";
import * as OrderingModule from "../ordering/infrastructure/ordering-module";

// Host は各コンテキストを組み立ててエンドポイントを登録するだけにする（ルール14）。
// ロジックや依存の組み立てはここに書かず、各コンテキストの *-module.ts に置く。

export type System = {
  readonly app: Hono;
  readonly catalog: CatalogModule.CatalogServices;
  readonly ordering: OrderingModule.OrderingServices;
  readonly inventory: InventoryModule.InventoryServices;
  /** アウトボックスの配信の対象（ルール15） */
  readonly outboxes: readonly OutboxSource[];
  readonly handlers: readonly MessageHandler[];
};

export const createSystem = (
  options: { readonly log: (message: string) => void } = { log: console.log },
): System => {
  // 各コンテキストを組み立てる。他のコンテキストには contracts の形（catalog.queries）だけを渡す
  const catalog = CatalogModule.compose();
  const ordering = OrderingModule.compose(catalog.queries, options);
  const inventory = InventoryModule.compose(options); // HTTP の入口はなく、注文のイベントを受けて動く

  const app = new Hono();
  CatalogModule.mapEndpoints(catalog, app); // カタログ: 製品の登録・見積もり（ワークフロー）と製品一覧（薄いクエリ）
  OrderingModule.mapEndpoints(ordering, app); // 注文: ワークフロー

  return {
    app,
    catalog,
    ordering,
    inventory,
    outboxes: [ordering.outbox, inventory.outbox],
    handlers: [...ordering.handlers, ...inventory.handlers],
  };
};

export const createApp = (options?: { readonly log: (message: string) => void }): Hono => createSystem(options).app;
