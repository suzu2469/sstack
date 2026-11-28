import type { FindOrder, SaveResolvedOrder } from "../domain/apply-stock-reservation";
import { OrderId } from "../domain/common/simple-types";
import type { SavePlacedOrder } from "../domain/place-order";
import { toContract as appliedToContract } from "./apply-stock-reservation/event-mapping";
import type { OrderingDatabase, OrderingTransaction } from "./ordering-database";
import { toContract as placedToContract } from "./place-order/event-mapping";

// ワークフローの依存（I/O）の実装。ドメインが関数の型として宣言したものを、DB を使って実装する（ルール7）。
// ここに書くのは「どう保存するか」だけ。何をいつ保存するかはワークフローが決める。

/** 注文の保存とイベントのアウトボックスへの記録を、1つのトランザクションで行う（ルール15） */
export const savePlacedOrder =
  (database: OrderingDatabase): SavePlacedOrder =>
  (order, events) =>
    database.transaction((tx) => {
      tx.saveOrder(order);
      events.forEach((placed) => tx.addToOutbox(placedToContract(placed)));
      return Promise.resolve();
    });

// 次の2つは、呼び出し側が始めたトランザクションの中で使う（読み込みから保存までを1つのトランザクションにする）

export const findOrder =
  (tx: OrderingTransaction): FindOrder =>
  (orderId) =>
    Promise.resolve(tx.findOrder(OrderId.value(orderId)));

export const saveResolvedOrder =
  (tx: OrderingTransaction): SaveResolvedOrder =>
  (order, applied) => {
    tx.saveOrder(order);
    tx.addToOutbox(appliedToContract(applied));
    return Promise.resolve();
  };
