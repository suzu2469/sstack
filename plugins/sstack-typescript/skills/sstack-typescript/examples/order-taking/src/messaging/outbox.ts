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
 * ハンドラーがメッセージを処理した結果（例外ではなく値で返す）。
 * - Handled: 処理し終えた（ドメインのエラーで終わった場合も含む。もう一度届けても結果は変わらない）
 * - RetryLater: あとで送り直してほしい（外の世界がまだ受け付けない、など）。配信はメッセージを配信済みにせず、
 *   次の回の配信でもう一度届ける
 * インフラの障害は、これまでどおり例外（reject）で伝える。そのメッセージも配信済みにならない。
 */
export type HandlerOutcome = "Handled" | "RetryLater";

/**
 * イベントハンドラー。同じメッセージが2回以上届くことがある（少なくとも1回の配信）ので、
 * 実装は冪等にする（receiveOnce を使い、処理済みのメッセージ ID を、状態の保存と同じトランザクションで記録する）。
 * ハンドラーに書くのは、腐敗防止層での変換・トランザクションの開始・ワークフローの呼び出しと、
 * ワークフローの結果を HandlerOutcome に読み替えることだけ。業務の判断はワークフローに置く。
 */
export type MessageHandler = {
  readonly eventType: string;
  readonly handle: (message: OutboxMessage) => Promise<HandlerOutcome>;
};

/**
 * 特定のイベントを受け取るハンドラーを作る。
 * 例: handlerFor<OrderingEventDto>()("OrderPlaced", async (messageId, orderPlaced) => { ...; return "Handled"; })
 */
export const handlerFor =
  <E extends ContractEvent>() =>
  <T extends E["type"]>(
    eventType: T,
    handle: (messageId: string, data: Extract<E, { readonly type: T }>["data"]) => Promise<HandlerOutcome>,
  ): MessageHandler => ({
    eventType,
    // eventType が一致するメッセージだけが渡される（dispatchPending が eventType で振り分ける）
    handle: (message) => handle(message.id, message.event.data),
  });

/** 処理済みのメッセージの記録（受け取る側のコンテキストの DB のテーブル。本番では状態と同じ DB に置く） */
export type Inbox = {
  readonly isProcessed: (messageId: string) => boolean;
  readonly markProcessed: (messageId: string) => void;
};

/**
 * 同じメッセージを2回処理しない（冪等。ルール15）。受け取る側のトランザクションの中で呼ぶ。
 * 処理済みの記録はワークフローの書き込みと同じトランザクションに入るので、
 * handle が reject すれば記録ごと取り消され、メッセージはもう一度配信される。
 */
export const receiveOnce = async (inbox: Inbox, messageId: string, handle: () => Promise<void>): Promise<void> => {
  if (inbox.isProcessed(messageId)) return;
  inbox.markProcessed(messageId);
  await handle();
};
