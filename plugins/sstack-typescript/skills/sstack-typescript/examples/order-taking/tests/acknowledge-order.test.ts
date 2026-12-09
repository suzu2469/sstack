import { describe, expect, it } from "vitest";
import {
  acknowledgeOrder,
  type AcknowledgeOrderDependencies,
  type OrderAcknowledgmentSent,
  type SendResult,
} from "../src/ordering/domain/acknowledge-order";
import type { OrderState, PricedOrder } from "../src/ordering/domain/common/order-lifecycle";
import {
  BillingAmount,
  EmailAddress,
  OrderId,
  OrderLineId,
  OrderQuantity,
  Price,
  ProductCode,
  String50,
  ZipCode,
} from "../src/ordering/domain/common/simple-types";
import type { Result } from "../src/lib/result";

// 確認メールのワークフローのテスト。読み込み・送信・保存の依存は関数なので、記録して確かめる。
// テストの名前の（）は、docs/workflows/acknowledge-order.qnt のシナリオ（run 〜Test）。

const orFail = <T, E>(result: Result<T, E>): T => {
  if (!result.ok) throw new Error(`テストデータが不正です: ${JSON.stringify(result.error)}`);
  return result.value;
};

const orderId = orFail(OrderId.create("OrderId", "ORDER-1"));
const productCode = orFail(ProductCode.create("ProductCode", "W1234"));
const address = {
  addressLine1: orFail(String50.create("AddressLine1", "千代田1-1")),
  addressLine2: undefined,
  city: orFail(String50.create("City", "千代田区")),
  zipCode: orFail(ZipCode.create("ZipCode", "100-0001")),
};
const pricedOrder: PricedOrder = {
  orderId,
  customerInfo: {
    name: { firstName: orFail(String50.create("FirstName", "太郎")), lastName: orFail(String50.create("LastName", "山田")) },
    emailAddress: orFail(EmailAddress.create("EmailAddress", "taro@example.com")),
  },
  shippingAddress: address,
  billingAddress: address,
  amountToBill: orFail(BillingAmount.create("BillingAmount", 20)),
  lines: [
    {
      orderLineId: orFail(OrderLineId.create("OrderLineId", "LINE-1")),
      productCode,
      quantity: orFail(OrderQuantity.create("Quantity", productCode, 2)),
      linePrice: orFail(Price.create("Price", 20)),
    },
  ],
};

type Recorded = { readonly sent: string[]; readonly saved: OrderAcknowledgmentSent[] };

/** 送ったことの記録（saved）は、次の実行の WasAcknowledged が読む。送信サービスの答えは、呼ばれた順に sendResults から返す */
const dependencies = (
  state: OrderState | undefined,
  options: { readonly alreadyAcknowledged?: boolean; readonly sendResults?: readonly SendResult[] } = {},
): AcknowledgeOrderDependencies & Recorded => {
  const sent: string[] = [];
  const saved: OrderAcknowledgmentSent[] = [];
  const sendResults = [...(options.sendResults ?? [])];
  return {
    sent,
    saved,
    findOrder: () => Promise.resolve(state),
    wasAcknowledged: () => Promise.resolve((options.alreadyAcknowledged ?? false) || saved.length > 0),
    createOrderAcknowledgmentLetter: () => ({ kind: "HtmlString", html: "<p>ありがとうございます</p>" }),
    sendOrderAcknowledgment: (acknowledgment) => {
      const result = sendResults.shift() ?? "Sent";
      // 送信サービスが受け付けたメールだけを、送ったメールとして数える
      if (result === "Sent") sent.push(EmailAddress.value(acknowledgment.emailAddress));
      return Promise.resolve(result);
    },
    saveAcknowledgment: (acknowledgment) => {
      saved.push(acknowledgment);
      return Promise.resolve();
    },
  };
};

describe("確認メールを送る", () => {
  it("受け付けた注文に確認メールを送り、送ったことを保存する（placedOrderGetsMailTest）", async () => {
    const deps = dependencies({ kind: "PendingStock", order: pricedOrder });
    const result = orFail(await acknowledgeOrder(deps)({ orderId }));
    expect(result.kind).toBe("AcknowledgmentSent");
    expect(deps.sent).toEqual(["taro@example.com"]);
    expect(deps.saved).toHaveLength(1);
  });

  it("すでに送ってあれば、もう一度は送らない（alreadyAcknowledgedOrderGetsNoSecondMailTest）", async () => {
    const deps = dependencies({ kind: "Confirmed", order: pricedOrder }, { alreadyAcknowledged: true });
    expect(orFail(await acknowledgeOrder(deps)({ orderId })).kind).toBe("AlreadyAcknowledged");
    expect(deps.sent).toEqual([]);
    expect(deps.saved).toEqual([]);
  });

  it("送信サービスが受け付けなければ NotSent で何も保存せず、送り直して受け付けられたら送って記録する（refusedMailRecordsNothingTest）", async () => {
    const deps = dependencies({ kind: "PendingStock", order: pricedOrder }, { sendResults: ["NotSent", "Sent"] });

    expect(orFail(await acknowledgeOrder(deps)({ orderId })).kind).toBe("NotSent");
    expect(deps.sent).toEqual([]);
    expect(deps.saved).toEqual([]);

    // 送り直し（受け取るハンドラーが「あとで送り直す」と答え、OrderPlaced がもう一度届いた）
    expect(orFail(await acknowledgeOrder(deps)({ orderId })).kind).toBe("AcknowledgmentSent");
    expect(deps.sent).toEqual(["taro@example.com"]);
    expect(deps.saved).toHaveLength(1);
  });

  it("注文が見つからなければ OrderNotFound で、メールは送らない（unknownOrderIsNotFoundTest）", async () => {
    const deps = dependencies(undefined);
    expect(await acknowledgeOrder(deps)({ orderId })).toMatchObject({ ok: false, error: { kind: "OrderNotFound" } });
    expect(deps.sent).toEqual([]);
    expect(deps.saved).toEqual([]);
  });
});
