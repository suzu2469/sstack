import type { MessageHandler, OutboxSource } from "./outbox";

// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、ハンドラーに渡す。
// ハンドラーが例外を投げたら配信済みにしない（次回もう一度配信する）。
// 本番ではメッセージブローカー（SQS、RabbitMQ など）に送る形に置き換えてよい。

/** 未配信のメッセージを配信し、配信した数を返す */
export const dispatchPending = async (
  sources: readonly OutboxSource[],
  handlers: readonly MessageHandler[],
): Promise<number> => {
  let dispatched = 0;
  for (const source of sources) {
    for (const message of source.getPending()) {
      for (const handler of handlers.filter((h) => h.eventType === message.event.type)) {
        await handler.handle(message);
      }
      source.markDispatched(message.id);
      dispatched += 1;
    }
  }
  return dispatched;
};

/** 1回の配信で新しいイベントが生まれることがあるので、なくなるまで繰り返す */
export const dispatchAll = async (
  sources: readonly OutboxSource[],
  handlers: readonly MessageHandler[],
): Promise<void> => {
  while ((await dispatchPending(sources, handlers)) > 0) {
    // 新しいイベントがなくなるまで繰り返す
  }
};

/** アウトボックスを定期的に配信する。止めるための関数を返す */
export const startOutboxRelay = (
  sources: readonly OutboxSource[],
  handlers: readonly MessageHandler[],
  options: { readonly intervalMs: number; readonly onError: (error: unknown) => void },
): (() => void) => {
  let running = false;
  const timer = setInterval(() => {
    if (running) return; // 前回の配信が終わっていなければ待つ
    running = true;
    dispatchAll(sources, handlers)
      .catch(options.onError) // 失敗したメッセージは配信済みにしていないので、次回もう一度配信される
      .finally(() => {
        running = false;
      });
  }, options.intervalMs);
  return () => clearInterval(timer);
};
