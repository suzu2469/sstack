import type { MessageHandler, OutboxSource } from "../../messaging/outbox";
import { reserveStock, type ReserveStockWorkflow } from "../domain/reserve-stock";
import { InventoryDatabase } from "./inventory-database";
import { createOrderPlacedHandler, type ReserveStockIn } from "./order-placed-handler";
import { getAvailableStock, saveStockReservation } from "./stock-storage";

// 在庫コンテキストの入口。Host は compose を呼ぶだけにする。
// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。

/** 在庫コンテキストを組み立てた結果 */
export type InventoryServices = {
  readonly database: InventoryDatabase;
  /** 在庫を引き当てる（1回の呼び出しが1つのトランザクション） */
  readonly reserveStock: ReserveStockWorkflow;
  /** アウトボックス（配信の対象） */
  readonly outbox: OutboxSource;
  /** 他のコンテキストのイベントを受け取るハンドラー */
  readonly handlers: readonly MessageHandler[];
};

export type InventoryOptions = { readonly log: (message: string) => void };

/** 合成ルート（ルール7）: ワークフローに依存（I/O）を渡して組み立てる */
export const compose = (options: InventoryOptions = { log: console.log }): InventoryServices => {
  const database = new InventoryDatabase(); // 本番では DB 接続

  // 読み込みから保存までを1つのトランザクションにするため、トランザクションごとに依存を渡して組み立てる
  const reserveStockIn: ReserveStockIn = (tx) =>
    reserveStock({ getAvailableStock: getAvailableStock(tx), saveStockReservation: saveStockReservation(tx) });

  return {
    database,
    reserveStock: (command) => database.transaction((tx) => reserveStockIn(tx)(command)),
    outbox: database.outboxSource,
    handlers: [createOrderPlacedHandler(database, reserveStockIn, options.log)],
  };
};
