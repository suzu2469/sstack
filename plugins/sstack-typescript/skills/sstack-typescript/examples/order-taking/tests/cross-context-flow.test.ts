import { describe, expect, it } from "vitest";
import { createSystem, type System } from "../src/host/app";
import type { MessageHandler, OutboxMessage } from "../src/messaging/outbox";
import { dispatchAll } from "../src/messaging/outbox-relay";
import { acknowledgeOrder, type SaveAcknowledgment } from "../src/ordering/domain/acknowledge-order";
import { applyStockReservation } from "../src/ordering/domain/apply-stock-reservation";
import type { OrderState } from "../src/ordering/domain/common/order-lifecycle";
import { EmailAddress, ProductCode } from "../src/ordering/domain/common/simple-types";
import { createOrderPlacedHandler } from "../src/ordering/infrastructure/acknowledge-order/order-placed-handler";
import { createStockReservationHandlers } from "../src/ordering/infrastructure/apply-stock-reservation/stock-reservation-handlers";
import {
  findCommittedOrder,
  findOrder,
  saveAcknowledgment,
  wasAcknowledged,
} from "../src/ordering/infrastructure/order-storage";

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の組み立て（createSystem）を使い、アウトボックスの配信だけをテストから手で進める。
// テストの名前の（）は、docs/workflows/event-flow.qnt のシナリオ（run 〜Test）。

const placeOrder = async (system: System, orderId: string, productCode: string, quantity: number) => {
  const address = { addressLine1: "千代田1-1", addressLine2: "", city: "千代田区", zipCode: "100-0001" };
  const result = await system.ordering.placeOrder({
    orderId,
    customerInfo: { firstName: "太郎", lastName: "山田", emailAddress: "taro@example.com" },
    shippingAddress: address,
    billingAddress: address,
    lines: [{ orderLineId: "LINE-1", productCode, quantity }],
  });
  expect(result.ok).toBe(true);
};

// 1回の配信（本番では startOutboxRelay が定期的に行う）。新しく配信済みにしたものがなくなるまで繰り返す
const dispatch = (system: System) => dispatchAll(system.outboxes, system.handlers);

const orderOf = (system: System, orderId: string): OrderState => {
  const order = system.ordering.database.findOrder(orderId);
  if (order === undefined) throw new Error(`注文 ${orderId} が見つかりません`);
  return order;
};

const pendingTypes = (system: System) => system.outboxes.flatMap((outbox) => outbox.getPending().map((m) => m.event.type));

const orderPlacedOf = (system: System): OutboxMessage => {
  const orderPlaced = system.ordering.outbox.getPending().find((message) => message.event.type === "OrderPlaced");
  if (orderPlaced === undefined) throw new Error("OrderPlaced がアウトボックスにありません");
  return orderPlaced;
};

/** 送信サービスの代わり。accepts が false の間は受け付けない（NotSent） */
type MailService = { accepts: boolean; attempts: number; readonly sent: string[] };

/**
 * 確認メールのハンドラーだけを、本物と同じ部品で、送信サービス（と、必要なら送ったことの保存）を差し替えて組み立てる。
 * ほかのハンドラー（在庫の引き当て、引き当て結果の反映）は本物のまま。OrderAcknowledgmentSent を受け取って記録する
 * ハンドラーも足す（送ったことの記録のイベントが、いくつ出たかを数えるため）
 */
const handlersWith = (
  system: System,
  mailService: MailService,
  acknowledgments: OutboxMessage[],
  save: SaveAcknowledgment = saveAcknowledgment(system.ordering.database),
): readonly MessageHandler[] => {
  const acknowledge = acknowledgeOrder({
    findOrder: findCommittedOrder(system.ordering.database),
    wasAcknowledged: wasAcknowledged(system.ordering.database),
    createOrderAcknowledgmentLetter: () => ({ kind: "HtmlString", html: "<p>ご注文を承りました</p>" }),
    sendOrderAcknowledgment: (acknowledgment) => {
      mailService.attempts += 1;
      if (!mailService.accepts) return Promise.resolve("NotSent");
      mailService.sent.push(EmailAddress.value(acknowledgment.emailAddress));
      return Promise.resolve("Sent");
    },
    saveAcknowledgment: save,
  });
  const recordAcknowledgment: MessageHandler = {
    eventType: "OrderAcknowledgmentSent",
    handle: (message) => {
      acknowledgments.push(message);
      return Promise.resolve("Handled");
    },
  };
  return [
    ...system.ordering.handlers.filter((handler) => handler.eventType !== "OrderPlaced"),
    createOrderPlacedHandler(acknowledge, () => {}),
    ...system.inventory.handlers,
    recordAcknowledgment,
  ];
};

describe("注文 → 在庫 → 注文", () => {
  it("確認メールはコミットの後に OrderPlaced を受けて1回だけ送られ、もう一度届いても2回目は送らない（redeliveredOrderPlacedSendsNoSecondMailTest）", async () => {
    const mails: string[] = [];
    const system = createSystem({ log: (message) => void (message.startsWith("[メール送信]") && mails.push(message)) });
    await placeOrder(system, "ORDER-6", "W1234", 1);
    expect(mails).toEqual([]); // 注文の受付ではまだ送らない

    const orderPlaced = orderPlacedOf(system);

    await dispatch(system);
    expect(mails).toHaveLength(1);

    // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
    for (const handler of system.handlers.filter((h) => h.eventType === "OrderPlaced")) {
      expect(await handler.handle(orderPlaced)).toBe("Handled");
    }
    await dispatch(system);
    expect(mails).toHaveLength(1);
  });

  it("注文した直後は引き当て待ちで、在庫が引き当てられると確定し、確認メールを1回送り、メッセージはすべて配信済みになる（orderIsReservedConfirmedAndAcknowledgedTest）", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-1", "W1234", 3);
    expect(orderOf(system, "ORDER-1").kind).toBe("PendingStock");

    await dispatch(system);

    expect(orderOf(system, "ORDER-1").kind).toBe("Confirmed");
    expect(system.inventory.database.availableOf("W1234")).toBe(97);
    expect(system.ordering.database.isAcknowledged("ORDER-1")).toBe(true);
    expect(pendingTypes(system)).toEqual([]);
  });

  it("在庫が足りなければ注文は取り消され、在庫は減らない（shortStockCancelsOrderAndKeepsStockTest）", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-2", "W5678", 10); // 在庫は 5

    await dispatch(system);

    const order = orderOf(system, "ORDER-2");
    expect(order.kind).toBe("Cancelled");
    if (order.kind === "Cancelled") expect(order.shortProducts.map(ProductCode.value)).toEqual(["W5678"]);
    expect(system.inventory.database.availableOf("W5678")).toBe(5);
  });

  it("取り消した注文にも、確認メールを送る（cancelledOrderStillGetsMailTest）", async () => {
    const mails: string[] = [];
    const system = createSystem({ log: (message) => void (message.startsWith("[メール送信]") && mails.push(message)) });
    await placeOrder(system, "ORDER-7", "W5678", 10); // 在庫は 5

    await dispatch(system);

    expect(orderOf(system, "ORDER-7").kind).toBe("Cancelled");
    expect(mails).toHaveLength(1);
    expect(system.ordering.database.isAcknowledged("ORDER-7")).toBe(true);
  });

  it("明細のない注文は受け付けないので、OrderPlaced は出ず、在庫の引き当てにも届かない（emptyOrderIsNotPlacedTest）", async () => {
    const system = createSystem({ log: () => {} });
    const address = { addressLine1: "千代田1-1", addressLine2: "", city: "千代田区", zipCode: "100-0001" };
    const result = await system.ordering.placeOrder({
      orderId: "ORDER-8",
      customerInfo: { firstName: "太郎", lastName: "山田", emailAddress: "taro@example.com" },
      shippingAddress: address,
      billingAddress: address,
      lines: [],
    });

    expect(result).toMatchObject({ ok: false, error: { kind: "Validation", error: { fieldName: "Lines" } } });
    expect(system.ordering.database.findOrder("ORDER-8")).toBeUndefined();
    expect(pendingTypes(system)).toEqual([]);
  });

  it("同じイベントが2回届いても在庫は1回しか減らない（duplicateOrderPlacedReducesStockOnceTest）", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-3", "W1234", 3);
    const orderPlaced = orderPlacedOf(system);

    await dispatch(system);

    // 同じメッセージをもう一度配信する（少なくとも1回の配信では起こりうる）
    for (const handler of system.handlers.filter((h) => h.eventType === "OrderPlaced")) {
      await handler.handle(orderPlaced);
    }
    await dispatch(system);

    expect(system.inventory.database.availableOf("W1234")).toBe(97);
    expect(orderOf(system, "ORDER-3").kind).toBe("Confirmed");
  });

  it("送信サービスが受け付けなければ、何も記録せず OrderPlaced を配信済みにしない。ほかのメッセージは同じ回に配信し、次の回に送り直して1回だけ記録する（refusedMailIsRetriedUntilSentTest）", async () => {
    const system = createSystem({ log: () => {} });
    const mailService: MailService = { accepts: false, attempts: 0, sent: [] };
    const acknowledgments: OutboxMessage[] = [];
    const handlers = handlersWith(system, mailService, acknowledgments);
    await placeOrder(system, "ORDER-1", "W1234", 2);

    // 1回目の配信: 送信サービスが受け付けない
    await dispatchAll(system.outboxes, handlers);

    expect(mailService.attempts).toBe(1); // 送り直しを待つメッセージは、同じ回の中では届け直さない（繰り返しが終わる）
    expect(mailService.sent).toEqual([]);
    expect(system.ordering.database.isAcknowledged("ORDER-1")).toBe(false);
    expect(acknowledgments).toEqual([]);
    // OrderPlaced だけが配信済みにならずに残る。後ろの BillableOrderPlaced と、在庫の StockReserved は同じ回に配信された
    expect(pendingTypes(system)).toEqual(["OrderPlaced"]);
    expect(orderOf(system, "ORDER-1").kind).toBe("Confirmed");
    expect(system.inventory.database.availableOf("W1234")).toBe(98);

    // 2回目の配信: 送信サービスが受け付ける。同じ OrderPlaced がもう一度届き、在庫の引き当ては2回目を捨てる
    mailService.accepts = true;
    await dispatchAll(system.outboxes, handlers);

    expect(mailService.sent).toEqual(["taro@example.com"]);
    expect(system.ordering.database.isAcknowledged("ORDER-1")).toBe(true);
    expect(acknowledgments.map((message) => message.event.data)).toEqual([
      { orderId: "ORDER-1", emailAddress: "taro@example.com" },
    ]);
    expect(pendingTypes(system)).toEqual([]);
    expect(system.inventory.database.availableOf("W1234")).toBe(98);

    // 3回目の配信: もう配信するものはない
    await dispatchAll(system.outboxes, handlers);
    expect(mailService.attempts).toBe(2);
  });

  it("送信と記録の間で落ちると、もう一度届いたときに確認メールが2回送られるが、記録は1つだけ残る（crashBetweenSendAndRecordSendsSecondMailTest）", async () => {
    const system = createSystem({ log: () => {} });
    const mailService: MailService = { accepts: true, attempts: 0, sent: [] };
    const acknowledgments: OutboxMessage[] = [];
    const save = saveAcknowledgment(system.ordering.database);
    const crashes = { remaining: 1 };
    const crashingOnce: SaveAcknowledgment = (acknowledgment) => {
      if (crashes.remaining === 0) return save(acknowledgment);
      crashes.remaining -= 1;
      return Promise.reject(new Error("送信の後、記録の前に落ちた"));
    };
    const handlers = handlersWith(system, mailService, acknowledgments, crashingOnce);
    await placeOrder(system, "ORDER-1", "W1234", 1);

    await expect(dispatchAll(system.outboxes, handlers)).rejects.toThrow("送信の後、記録の前に落ちた");
    expect(pendingTypes(system)).toContain("OrderPlaced");

    await dispatchAll(system.outboxes, handlers);

    expect(mailService.sent).toEqual(["taro@example.com", "taro@example.com"]);
    expect(system.ordering.database.isAcknowledged("ORDER-1")).toBe(true);
    expect(acknowledgments).toHaveLength(1);
  });

  it("ワークフローの保存で障害が起きたら、処理済みの記録も取り消され、もう一度配信される", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-5", "W1234", 2);

    // 注文側の「確定の保存」だけが失敗するハンドラーを、本物と同じ部品で組み立てる
    const failingSave = createStockReservationHandlers(
      system.ordering.database,
      (tx) =>
        applyStockReservation({
          findOrder: findOrder(tx),
          saveResolvedOrder: () => Promise.reject(new Error("一時的な障害")),
        }),
      () => {},
    );
    const flaky = [...system.handlers.filter((h) => !failingSave.some((f) => f.eventType === h.eventType)), ...failingSave];

    await expect(dispatchAll(system.outboxes, flaky)).rejects.toThrow("一時的な障害");
    expect(orderOf(system, "ORDER-5").kind).toBe("PendingStock");

    await dispatch(system); // 障害が直ったあとの配信。処理済みになっていないので、もう一度処理される

    expect(orderOf(system, "ORDER-5").kind).toBe("Confirmed");
    expect(system.inventory.database.availableOf("W1234")).toBe(98);
  });

  it("ハンドラーが失敗したメッセージは配信済みにならず、次回もう一度配信される", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-4", "W1234", 1);

    const failing = system.handlers.map((handler) =>
      handler.eventType === "OrderPlaced"
        ? { ...handler, handle: () => Promise.reject(new Error("一時的な障害")) }
        : handler,
    );
    await expect(dispatchAll(system.outboxes, failing)).rejects.toThrow("一時的な障害");
    expect(orderOf(system, "ORDER-4").kind).toBe("PendingStock");

    await dispatch(system); // 障害が直ったあとの配信

    expect(orderOf(system, "ORDER-4").kind).toBe("Confirmed");
  });
});
