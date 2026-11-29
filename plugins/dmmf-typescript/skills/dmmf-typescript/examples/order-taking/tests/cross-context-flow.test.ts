import { describe, expect, it } from "vitest";
import { createSystem, type System } from "../src/host/app";
import { dispatchAll } from "../src/messaging/outbox-relay";
import { applyStockReservation } from "../src/ordering/domain/apply-stock-reservation";
import type { OrderState } from "../src/ordering/domain/common/order-lifecycle";
import { createStockReservationHandlers } from "../src/ordering/infrastructure/apply-stock-reservation/stock-reservation-handlers";
import { findOrder } from "../src/ordering/infrastructure/order-storage";
import { ProductCode } from "../src/ordering/domain/common/simple-types";

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の組み立て（createSystem）を使い、アウトボックスの配信だけをテストから手で進める。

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

// 新しいイベントがなくなるまで配信する（本番では startOutboxRelay が定期的に行う）
const dispatch = (system: System) => dispatchAll(system.outboxes, system.handlers);

const orderOf = (system: System, orderId: string): OrderState => {
  const order = system.ordering.database.findOrder(orderId);
  if (order === undefined) throw new Error(`注文 ${orderId} が見つかりません`);
  return order;
};

describe("注文 → 在庫 → 注文", () => {
  it("確認メールはコミットの後に OrderPlaced を受けて1回だけ送られる", async () => {
    const mails: string[] = [];
    const system = createSystem({ log: (message) => void (message.startsWith("[メール送信]") && mails.push(message)) });
    await placeOrder(system, "ORDER-6", "W1234", 1);
    expect(mails).toEqual([]); // 注文の受付ではまだ送らない

    const orderPlaced = system.ordering.outbox.getPending().find((message) => message.event.type === "OrderPlaced");
    if (orderPlaced === undefined) throw new Error("OrderPlaced がアウトボックスにありません");

    await dispatch(system);
    expect(mails).toHaveLength(1);

    // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
    for (const handler of system.handlers.filter((h) => h.eventType === "OrderPlaced")) {
      await handler.handle(orderPlaced);
    }
    await dispatch(system);
    expect(mails).toHaveLength(1);
  });

  it("注文した直後は引き当て待ちで、在庫が引き当てられると確定する", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-1", "W1234", 3);
    expect(orderOf(system, "ORDER-1").kind).toBe("PendingStock");

    await dispatch(system);

    expect(orderOf(system, "ORDER-1").kind).toBe("Confirmed");
    expect(system.inventory.database.availableOf("W1234")).toBe(97);
  });

  it("在庫が足りなければ注文は取り消され、在庫は減らない", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-2", "W5678", 10); // 在庫は 5

    await dispatch(system);

    const order = orderOf(system, "ORDER-2");
    expect(order.kind).toBe("Cancelled");
    if (order.kind === "Cancelled") expect(order.shortProducts.map(ProductCode.value)).toEqual(["W5678"]);
    expect(system.inventory.database.availableOf("W5678")).toBe(5);
  });

  it("同じイベントが2回届いても在庫は1回しか減らない", async () => {
    const system = createSystem({ log: () => {} });
    await placeOrder(system, "ORDER-3", "W1234", 3);
    const orderPlaced = system.ordering.outbox.getPending().find((message) => message.event.type === "OrderPlaced");
    if (orderPlaced === undefined) throw new Error("OrderPlaced がアウトボックスにありません");

    await dispatch(system);

    // 同じメッセージをもう一度配信する（少なくとも1回の配信では起こりうる）
    for (const handler of system.handlers.filter((h) => h.eventType === "OrderPlaced")) {
      await handler.handle(orderPlaced);
    }
    await dispatch(system);

    expect(system.inventory.database.availableOf("W1234")).toBe(97);
    expect(orderOf(system, "ORDER-3").kind).toBe("Confirmed");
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
