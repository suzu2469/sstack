import type { SaveAcknowledgment, WasAcknowledged } from "../domain/acknowledge-order";
import type { SaveResolvedOrder } from "../domain/apply-stock-reservation";
import type { FindOrder } from "../domain/common/order-lifecycle";
import { OrderId } from "../domain/common/simple-types";
import type { SavePlacedOrder } from "../domain/place-order";
import { toContract as acknowledgmentToContract } from "./acknowledge-order/event-mapping";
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

// 次の3つは、確認メールのワークフロー（トランザクションで包まない）が使う。保存は自分でトランザクションを持つ

export const findCommittedOrder =
  (database: OrderingDatabase): FindOrder =>
  (orderId) =>
    Promise.resolve(database.findOrder(OrderId.value(orderId)));

export const wasAcknowledged =
  (database: OrderingDatabase): WasAcknowledged =>
  (orderId) =>
    Promise.resolve(database.isAcknowledged(OrderId.value(orderId)));

/** 確認メールを送った記録と、公開イベントのアウトボックスへの記録を、1つのトランザクションで行う */
export const saveAcknowledgment =
  (database: OrderingDatabase): SaveAcknowledgment =>
  (acknowledgment) =>
    database.transaction((tx) => {
      tx.markAcknowledged(OrderId.value(acknowledgment.orderId));
      tx.addToOutbox(acknowledgmentToContract(acknowledgment));
      return Promise.resolve();
    });
