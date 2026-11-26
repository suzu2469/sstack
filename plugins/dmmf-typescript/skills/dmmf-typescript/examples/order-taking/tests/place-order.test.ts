import { describe, expect, it } from "vitest";
import { ok } from "../src/lib/result";
import { BillingAmount, Price } from "../src/ordering/domain/common/simple-types";
import {
  placeOrder,
  type PlaceOrderEvent,
  type PlaceOrderWorkflow,
  type UnvalidatedAddress,
  type UnvalidatedOrder,
} from "../src/ordering/domain/place-order";

// 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる
const createWorkflow = (productExists: boolean, unitPrice: number): PlaceOrderWorkflow => {
  const price = Price.create("Price", unitPrice);
  if (!price.ok) throw new Error(`テストの単価が不正です: ${price.error.message}`);

  return placeOrder({
    checkProductCodeExists: () => productExists,
    checkAddressExists: (address) => Promise.resolve(ok({ kind: "CheckedAddress", address })),
    getProductPrice: () => price.value,
    createOrderAcknowledgmentLetter: () => ({ kind: "HtmlString", html: "<p>ありがとうございます</p>" }),
    sendOrderAcknowledgment: () => Promise.resolve("Sent"),
  });
};

const address: UnvalidatedAddress = {
  addressLine1: "千代田1-1",
  addressLine2: "",
  city: "千代田区",
  zipCode: "100-0001",
};

const createOrder = (emailAddress: string, productCode: string, quantity: number): UnvalidatedOrder => ({
  orderId: "ORDER-001",
  customerInfo: { firstName: "太郎", lastName: "山田", emailAddress },
  shippingAddress: address,
  billingAddress: address,
  lines: [{ orderLineId: "LINE-1", productCode, quantity }],
});

const kinds = (events: readonly PlaceOrderEvent[]) => events.map((e) => e.kind);

describe("注文を受け付ける", () => {
  it("正しい注文ならイベントが3つ発行される", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "W1234", 2));
    expect(result.ok && kinds(result.value)).toEqual(["OrderPlaced", "BillableOrderPlaced", "AcknowledgmentSent"]);
  });

  it("請求額は単価と数量から計算される", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "W1234", 3));
    if (!result.ok) throw new Error("成功するはずでした");
    const [first] = result.value;
    if (first?.kind !== "OrderPlaced") throw new Error("最初のイベントは OrderPlaced のはずでした");
    expect(BillingAmount.value(first.order.amountToBill)).toBe(30);
  });

  it("メールアドレスが不正なら検証エラー", async () => {
    const result = await createWorkflow(true, 10)(createOrder("not-an-email", "W1234", 2));
    expect(result).toEqual({
      ok: false,
      error: { kind: "Validation", error: expect.objectContaining({ fieldName: "EmailAddress" }) },
    });
  });

  it("存在しない製品なら検証エラー", async () => {
    const result = await createWorkflow(false, 10)(createOrder("taro@example.com", "W1234", 2));
    expect(result).toEqual({
      ok: false,
      error: { kind: "Validation", error: expect.objectContaining({ fieldName: "ProductCode" }) },
    });
  });

  it("ウィジェットの数量が小数なら検証エラー", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "W1234", 1.5));
    expect(result).toEqual({
      ok: false,
      error: { kind: "Validation", error: expect.objectContaining({ fieldName: "Quantity" }) },
    });
  });

  it("明細金額が上限を超えたら価格計算エラー", async () => {
    const result = await createWorkflow(true, 500)(createOrder("taro@example.com", "W1234", 3));
    expect(result).toEqual({ ok: false, error: { kind: "Pricing", error: expect.anything() } });
  });

  it("請求額が0ならBillableOrderPlacedは発行されない", async () => {
    const result = await createWorkflow(true, 0)(createOrder("taro@example.com", "W1234", 1));
    expect(result.ok && kinds(result.value)).toEqual(["OrderPlaced", "AcknowledgmentSent"]);
  });
});
