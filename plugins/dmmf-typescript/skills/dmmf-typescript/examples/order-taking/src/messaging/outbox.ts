import { randomUUID } from "node:crypto";

// メッセージングの技術的な部品（アウトボックス、配信、イベントハンドラー）。業務の概念は置かない。
// 各コンテキストの infrastructure と host から使う。domain と contracts からは使わない（ルール14・15）。

/** 公開契約（contracts）のイベント。type で種類を区別する */
export type ContractEvent = { readonly type: string; readonly data: unknown };

/**
 * アウトボックスに記録するメッセージ（ルール15）。
 * 状態の保存と同じトランザクションで記録し、コミット後に配信する。本番では JSON にしてテーブルに保存する。
 */
export type OutboxMessage = {
  readonly id: string;
  readonly event: ContractEvent;
  readonly occurredAt: Date;
};

export const createOutboxMessage = (event: ContractEvent, occurredAt: Date): OutboxMessage => ({
  id: randomUUID(),
  event,
  occurredAt,
});

/** 各コンテキストのアウトボックス（本番では各コンテキストの DB のテーブル） */
export type OutboxSource = {
  readonly getPending: () => readonly OutboxMessage[];
  readonly markDispatched: (messageId: string) => void;
};

/**
 * イベントハンドラー。同じメッセージが2回以上届くことがある（少なくとも1回の配信）ので、
 * 実装は冪等にする（処理済みのメッセージ ID を、状態の保存と同じトランザクションで記録する）。
 */
export type MessageHandler = {
  readonly eventType: string;
  readonly handle: (message: OutboxMessage) => Promise<void>;
};

/**
 * 特定のイベントを受け取るハンドラーを作る。
 * 例: handlerFor<OrderingEventDto>()("OrderPlaced", async (messageId, orderPlaced) => { ... })
 */
export const handlerFor =
  <E extends ContractEvent>() =>
  <T extends E["type"]>(
    eventType: T,
    handle: (messageId: string, data: Extract<E, { readonly type: T }>["data"]) => Promise<void>,
  ): MessageHandler => ({
    eventType,
    // eventType が一致するメッセージだけが渡される（dispatchPending が eventType で振り分ける）
    handle: (message) => handle(message.id, message.event.data),
  });
