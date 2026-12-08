import { createOutboxMessage, type ContractEvent, type Inbox, type OutboxMessage, type OutboxSource } from "../../messaging/outbox";
import type { OrderState } from "../domain/common/order-lifecycle";
import { OrderId } from "../domain/common/simple-types";

/** トランザクションの中でできる操作（本番では DB のトランザクションの中で SQL を発行する） */
export type OrderingTransaction = Inbox & {
  readonly findOrder: (orderId: string) => OrderState | undefined;
  readonly saveOrder: (order: OrderState) => void;
  readonly addToOutbox: (event: ContractEvent) => void;
  readonly markAcknowledged: (orderId: string) => void;
};

/**
 * 注文コンテキストの DB（本番では DB の接続）。
 * 注文・アウトボックス・処理済みメッセージを同じ DB に置き、transaction の中の書き込みを1つのトランザクションとしてまとめて反映する（ルール15）。
 * ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
 * infrastructure なので、クラスや可変な Map を使ってよい（ルール10はドメインだけに適用する）。
 */
export class OrderingDatabase {
  private readonly orders = new Map<string, OrderState>();
  private readonly outbox: OutboxMessage[] = [];
  private readonly dispatched = new Set<string>();
  private readonly processed = new Set<string>();
  private readonly acknowledged = new Set<string>();
  private queue: Promise<unknown> = Promise.resolve();

  /** コミット済みの注文を読む（テストや画面向けの読み込み用） */
  findOrder(orderId: string): OrderState | undefined {
    return this.orders.get(orderId);
  }

  /** コミット済みの記録で、確認メールを送ったかを読む */
  isAcknowledged(orderId: string): boolean {
    return this.acknowledged.has(orderId);
  }

  /**
   * work の中の書き込みを、work が成功したらすべて反映し、失敗（reject）したら何も反映しない。
   * トランザクションは1つずつ順に実行する（本番では DB の分離レベルや行ロックに任せる）。
   */
  transaction<T>(work: (tx: OrderingTransaction) => Promise<T>): Promise<T> {
    const run = async (): Promise<T> => {
      const orders = new Map<string, OrderState>();
      const outbox: ContractEvent[] = [];
      const processed = new Set<string>();
      const acknowledged = new Set<string>();
      const tx: OrderingTransaction = {
        findOrder: (orderId) => orders.get(orderId) ?? this.orders.get(orderId),
        saveOrder: (order) => {
          orders.set(OrderId.value(order.order.orderId), order);
        },
        addToOutbox: (event) => {
          outbox.push(event);
        },
        isProcessed: (messageId) => processed.has(messageId) || this.processed.has(messageId),
        markProcessed: (messageId) => {
          processed.add(messageId);
        },
        markAcknowledged: (orderId) => {
          acknowledged.add(orderId);
        },
      };

      const result = await work(tx);

      // コミット
      const now = new Date();
      orders.forEach((order, orderId) => this.orders.set(orderId, order));
      outbox.forEach((event) => this.outbox.push(createOutboxMessage(event, now)));
      processed.forEach((messageId) => this.processed.add(messageId));
      acknowledged.forEach((orderId) => this.acknowledged.add(orderId));
      return result;
    };

    const next = this.queue.then(run, run);
    this.queue = next.catch(() => undefined);
    return next;
  }

  readonly outboxSource: OutboxSource = {
    getPending: () => this.outbox.filter((message) => !this.dispatched.has(message.id)),
    markDispatched: (messageId) => {
      this.dispatched.add(messageId);
    },
  };
}
