import { describe, expect, it } from "vitest";
import type { HandlerOutcome, MessageHandler, OutboxMessage, OutboxSource } from "../src/messaging/outbox";
import { dispatchAll } from "../src/messaging/outbox-relay";

// アウトボックスの配信（src/messaging/outbox-relay.ts）のテスト。
// ハンドラーが「あとで送り直す」（RetryLater）と答えたときの扱いを確かめる
// （docs/workflows/event-flow.qnt の finishDelivery: どのハンドラーも送り直しを求めなければ配信済みにする）。

type MemoryOutbox = OutboxSource & { readonly add: (type: string) => void; readonly dispatched: readonly string[] };

const memoryOutbox = (types: readonly string[] = []): MemoryOutbox => {
  const messages: OutboxMessage[] = [];
  const dispatched: string[] = [];
  const add = (type: string) => {
    messages.push({ id: `m${messages.length + 1}`, event: { type, data: {} }, occurredAt: new Date(0) });
  };
  types.forEach(add);
  return {
    add,
    dispatched,
    getPending: () => messages.filter((message) => !dispatched.includes(message.id)),
    markDispatched: (messageId) => {
      dispatched.push(messageId);
    },
  };
};

/** 受け取ったメッセージの ID を received に記録し、answer() の答えを返すハンドラー */
const handler = (eventType: string, answer: () => HandlerOutcome, received: string[]): MessageHandler => ({
  eventType,
  handle: (message) => {
    received.push(message.id);
    return Promise.resolve(answer());
  },
});

const pendingIds = (outbox: OutboxSource) => outbox.getPending().map((message) => message.id);

describe("アウトボックスの配信", () => {
  it("「あとで送り直す」と答えられたメッセージは配信済みにせず、後ろのメッセージは同じ回に配信する", async () => {
    const outbox = memoryOutbox(["Refused", "Other"]);
    const received: string[] = [];

    await dispatchAll([outbox], [handler("Refused", () => "RetryLater", received), handler("Other", () => "Handled", received)]);

    expect(outbox.dispatched).toEqual(["m2"]);
    expect(pendingIds(outbox)).toEqual(["m1"]);
    expect(received).toEqual(["m1", "m2"]);
  });

  it("送り直しを待つメッセージは、次の回の配信でもう一度届き、処理し終えたら配信済みになる", async () => {
    const outbox = memoryOutbox(["Refused"]);
    const received: string[] = [];
    const service = { accepts: false };
    const handlers = [handler("Refused", () => (service.accepts ? "Handled" : "RetryLater"), received)];

    await dispatchAll([outbox], handlers);
    expect(pendingIds(outbox)).toEqual(["m1"]);

    service.accepts = true;
    await dispatchAll([outbox], handlers);
    expect(pendingIds(outbox)).toEqual([]);
    expect(received).toEqual(["m1", "m1"]);
  });

  it("受け取るハンドラーのうち1つでも「あとで送り直す」と答えたら配信済みにしないが、ほかのハンドラーにも渡す", async () => {
    const outbox = memoryOutbox(["OrderPlaced"]);
    const reserved: string[] = [];
    const mailed: string[] = [];

    await dispatchAll([outbox], [handler("OrderPlaced", () => "RetryLater", mailed), handler("OrderPlaced", () => "Handled", reserved)]);

    expect(mailed).toEqual(["m1"]);
    expect(reserved).toEqual(["m1"]);
    expect(pendingIds(outbox)).toEqual(["m1"]);
  });

  it("配信で新しいメッセージが生まれ続けても、送り直しを待つメッセージは同じ回の中で届け直さず、繰り返しは終わる", async () => {
    const outbox = memoryOutbox(["Refused", "Chain"]);
    const refused: string[] = [];
    const chained: string[] = [];
    // Chain を受けると、次の Chain を3回まで記録する（配信が新しいイベントを生む場合）
    const chain: MessageHandler = {
      eventType: "Chain",
      handle: (message) => {
        chained.push(message.id);
        if (chained.length < 4) outbox.add("Chain");
        return Promise.resolve("Handled");
      },
    };

    await dispatchAll([outbox], [handler("Refused", () => "RetryLater", refused), chain]);

    expect(chained).toHaveLength(4);
    expect(refused).toEqual(["m1"]);
    expect(pendingIds(outbox)).toEqual(["m1"]);
  });
});
