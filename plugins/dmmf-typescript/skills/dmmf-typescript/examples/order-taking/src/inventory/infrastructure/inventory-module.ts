import type { MessageHandler, OutboxSource } from "../../messaging/outbox";
import { StockProductCode, StockQuantity } from "../domain/common/simple-types";
import { reserveStock, type ReserveStockWorkflow } from "../domain/reserve-stock";
import { InventoryDatabase } from "./inventory-database";
import { createOrderPlacedHandler } from "./order-placed-handler";

// 在庫コンテキストの入口。Host は compose を呼ぶだけにする。
// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。

/** 在庫コンテキストを組み立てた結果 */
export type InventoryServices = {
  readonly database: InventoryDatabase;
  readonly reserveStock: ReserveStockWorkflow;
  /** アウトボックス（配信の対象） */
  readonly outbox: OutboxSource;
  /** 他のコンテキストのイベントを受け取るハンドラー */
  readonly handlers: readonly MessageHandler[];
};

/** 合成ルート（ルール7）: ワークフローに依存（I/O）を渡して組み立てる */
export const compose = (): InventoryServices => {
  const database = new InventoryDatabase(); // 本番では DB 接続

  const workflow = reserveStock((productCode) => {
    const available = StockQuantity.create("Stock", database.availableOf(StockProductCode.value(productCode)));
    if (!available.ok) throw new Error(`保存されている在庫数が不正です: ${available.error.message}`);
    return available.value;
  });

  return {
    database,
    reserveStock: workflow,
    outbox: database.outboxSource,
    handlers: [createOrderPlacedHandler(database, workflow)],
  };
};
