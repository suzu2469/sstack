import { createOutboxMessage, type ContractEvent, type OutboxMessage, type OutboxSource } from "../../messaging/outbox";
import type { OrderState } from "../domain/common/order-lifecycle";
import { OrderId } from "../domain/common/simple-types";

/** 1つのトランザクションでまとめて反映する変更 */
export type OrderingChange =
  | { readonly kind: "SaveOrder"; readonly order: OrderState }
  | { readonly kind: "AddToOutbox"; readonly event: ContractEvent }
  | { readonly kind: "MarkProcessed"; readonly messageId: string };

/**
 * 注文コンテキストの DB（本番では DB の接続とトランザクション）。
 * 注文・アウトボックス・処理済みメッセージを同じ DB に置き、commit で1つのトランザクションとしてまとめて反映する（ルール15）。
 * ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
 */
export class OrderingDatabase {
  private readonly orders = new Map<string, OrderState>();
  private readonly outbox: OutboxMessage[] = [];
  private readonly dispatched = new Set<string>();
  private readonly processed = new Set<string>();

  findOrder(orderId: string): OrderState | undefined {
    return this.orders.get(orderId);
  }

  isProcessed(messageId: string): boolean {
    return this.processed.has(messageId);
  }

  /** 変更のリストを、すべて反映するか、何も反映しないかのどちらかにする */
  commit(changes: readonly OrderingChange[], now: Date = new Date()): void {
    for (const change of changes) {
      switch (change.kind) {
        case "SaveOrder":
          this.orders.set(OrderId.value(change.order.order.orderId), change.order);
          break;
        case "AddToOutbox":
          this.outbox.push(createOutboxMessage(change.event, now));
          break;
        case "MarkProcessed":
          this.processed.add(change.messageId);
          break;
      }
    }
  }

  readonly outboxSource: OutboxSource = {
    getPending: () => this.outbox.filter((message) => !this.dispatched.has(message.id)),
    markDispatched: (messageId) => {
      this.dispatched.add(messageId);
    },
  };
}
