import { createOutboxMessage, type ContractEvent, type OutboxMessage, type OutboxSource } from "../../messaging/outbox";

/** 1つのトランザクションでまとめて反映する変更 */
export type InventoryChange =
  | { readonly kind: "DecreaseStock"; readonly productCode: string; readonly quantity: number }
  | { readonly kind: "AddToOutbox"; readonly event: ContractEvent }
  | { readonly kind: "MarkProcessed"; readonly messageId: string };

/**
 * 在庫コンテキストの DB（本番では DB の接続とトランザクション）。
 * 在庫・アウトボックス・処理済みメッセージを同じ DB に置き、commit で1つのトランザクションとしてまとめて反映する（ルール15）。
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

  availableOf(productCode: string): number {
    return this.stock.get(productCode) ?? 0;
  }

  isProcessed(messageId: string): boolean {
    return this.processed.has(messageId);
  }

  /** 変更のリストを、すべて反映するか、何も反映しないかのどちらかにする */
  commit(changes: readonly InventoryChange[], now: Date = new Date()): void {
    for (const change of changes) {
      switch (change.kind) {
        case "DecreaseStock":
          this.stock.set(change.productCode, this.availableOf(change.productCode) - change.quantity);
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
