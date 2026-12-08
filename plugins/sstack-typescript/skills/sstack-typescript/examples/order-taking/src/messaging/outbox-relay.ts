import type { HandlerOutcome, MessageHandler, OutboxMessage, OutboxSource } from "./outbox";

// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、受け取るハンドラーすべてに渡す（ルール15）。
// - すべてのハンドラーが処理し終え、どれも「あとで送り直す」（RetryLater）と答えなければ、配信済みにする。
// - どれかが「あとで送り直す」と答えたら、配信済みにせず、次の回の配信でもう一度届ける。ほかのハンドラーにはそのまま渡す
//  （受け取る側は冪等なので、もう一度届いたときに2回目を捨てる）。送り直しを待つメッセージがあっても、ほかのメッセージの配信は止めない。
// - ハンドラーが例外（インフラの障害）を投げたら、配信済みにせず、その回の配信をそこで止める（次の回にもう一度配信する）。
// 本番ではメッセージブローカー（SQS、RabbitMQ など）に送る形に置き換えてよい。

/** 1回の dispatchPending の結果 */
export type DispatchResult = {
  /** 配信済みにしたメッセージの数 */
  readonly dispatched: number;
  /** 「あとで送り直す」と答えられ、配信済みにしなかったメッセージの ID */
  readonly leftPending: readonly string[];
};

/** 1件のメッセージを、受け取るハンドラーすべてに順に渡す。どれかが「あとで送り直す」と答えたら RetryLater */
const deliver = async (message: OutboxMessage, handlers: readonly MessageHandler[]): Promise<HandlerOutcome> => {
  const outcomes: HandlerOutcome[] = [];
  for (const handler of handlers.filter((h) => h.eventType === message.event.type)) {
    outcomes.push(await handler.handle(message));
  }
  return outcomes.includes("RetryLater") ? "RetryLater" : "Handled";
};

/**
 * 未配信のメッセージを1件ずつ配信する。skip に入っている ID のメッセージは、今回は届けない
 * （dispatchAll が、同じ回の中で、送り直しを待つメッセージを何度も届けないようにするため）。
 */
export const dispatchPending = async (
  sources: readonly OutboxSource[],
  handlers: readonly MessageHandler[],
  skip: ReadonlySet<string> = new Set(),
): Promise<DispatchResult> => {
  let dispatched = 0;
  const leftPending: string[] = [];
  for (const source of sources) {
    for (const message of source.getPending().filter((pending) => !skip.has(pending.id))) {
      const outcome = await deliver(message, handlers);
      switch (outcome) {
        case "Handled":
          source.markDispatched(message.id);
          dispatched += 1;
          break;
        case "RetryLater":
          // 配信済みにしない。次の回の配信でもう一度届ける（この後のメッセージの配信は続ける）
          leftPending.push(message.id);
          break;
      }
    }
  }
  return { dispatched, leftPending };
};

/**
 * 1回の配信（定期的な配信の1回分）。配信で新しいイベントが生まれることがあるので、新しく配信済みにしたメッセージが
 * なくなるまで繰り返す。「あとで送り直す」と答えられたメッセージは配信済みに数えず、この回の中ではもう届けない
 * （数えたり届け続けたりすると、送り直しを待つメッセージがあるかぎり繰り返しが終わらない）。次の回の dispatchAll で届ける。
 */
export const dispatchAll = async (
  sources: readonly OutboxSource[],
  handlers: readonly MessageHandler[],
): Promise<void> => {
  const waitingForRetry = new Set<string>();
  let result: DispatchResult;
  do {
    result = await dispatchPending(sources, handlers, waitingForRetry);
    result.leftPending.forEach((messageId) => waitingForRetry.add(messageId));
  } while (result.dispatched > 0);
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
