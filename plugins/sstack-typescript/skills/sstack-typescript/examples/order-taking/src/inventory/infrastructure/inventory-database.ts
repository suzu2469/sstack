import { createOutboxMessage, type ContractEvent, type Inbox, type OutboxMessage, type OutboxSource } from "../../messaging/outbox";

/** トランザクションの中でできる操作（本番では DB のトランザクションの中で SQL を発行する） */
export type InventoryTransaction = Inbox & {
  readonly availableOf: (productCode: string) => number;
  readonly setStock: (productCode: string, quantity: number) => void;
  readonly addToOutbox: (event: ContractEvent) => void;
};

/**
 * 在庫コンテキストの DB（本番では DB の接続）。
 * 在庫・アウトボックス・処理済みメッセージを同じ DB に置き、transaction の中の書き込みを1つのトランザクションとしてまとめて反映する（ルール15）。
 * infrastructure なので、クラスや可変な Map を使ってよい（ルール10はドメインだけに適用する）。
 */
export class InventoryDatabase {
  private readonly stock = new Map<string, number>([
    ["W1234", 100],
    ["W5678", 5],
    ["G123", 50],
  ]);
  private readonly outbox: OutboxMessage[] = [];
  private readonly dispatched = new Set<string>();
  private readonly processed = new Set<string>();
  private queue: Promise<unknown> = Promise.resolve();

  /** コミット済みの在庫数を読む（テストや画面向けの読み込み用） */
  availableOf(productCode: string): number {
    return this.stock.get(productCode) ?? 0;
  }

  /**
   * work の中の書き込みを、work が成功したらすべて反映し、失敗（reject）したら何も反映しない。
   * トランザクションは1つずつ順に実行する（本番では DB の分離レベルや行ロックに任せる）。
   */
  transaction<T>(work: (tx: InventoryTransaction) => Promise<T>): Promise<T> {
    const run = async (): Promise<T> => {
      const stock = new Map<string, number>();
      const outbox: ContractEvent[] = [];
      const processed = new Set<string>();
      const tx: InventoryTransaction = {
        availableOf: (productCode) => stock.get(productCode) ?? this.availableOf(productCode),
        setStock: (productCode, quantity) => {
          stock.set(productCode, quantity);
        },
        addToOutbox: (event) => {
          outbox.push(event);
        },
        isProcessed: (messageId) => processed.has(messageId) || this.processed.has(messageId),
        markProcessed: (messageId) => {
          processed.add(messageId);
        },
      };

      const result = await work(tx);

      // コミット
      const now = new Date();
      stock.forEach((quantity, productCode) => this.stock.set(productCode, quantity));
      outbox.forEach((event) => this.outbox.push(createOutboxMessage(event, now)));
      processed.forEach((messageId) => this.processed.add(messageId));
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
