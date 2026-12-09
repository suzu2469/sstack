import { describe, expect, it } from "vitest";
import { err, ok } from "../src/lib/result";
import { BillingAmount, Price } from "../src/ordering/domain/common/simple-types";
import type { PendingStockOrder } from "../src/ordering/domain/common/order-lifecycle";
import {
  placeOrder,
  type PlaceOrderDependencies,
  type PlaceOrderEvent,
  type PlaceOrderWorkflow,
  type UnvalidatedAddress,
  type UnvalidatedOrder,
  type UnvalidatedOrderLine,
} from "../src/ordering/domain/place-order";

type Saved = { readonly order: PendingStockOrder; readonly events: readonly PlaceOrderEvent[] };

// 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる。
// 保存の依存も関数なので、保存された内容を配列に記録して確かめる。
// テストの名前の（）は、docs/workflows/place-order.qnt のシナリオ（run 〜Test）。
const createDependencies = (productExists: boolean, unitPrice: number, saved: Saved[] = []): PlaceOrderDependencies => {
  const price = Price.create("Price", unitPrice);
  if (!price.ok) throw new Error(`テストの単価が不正です: ${price.error.message}`);

  return {
    checkProductCodeExists: () => productExists,
    checkAddressExists: (address) => Promise.resolve(ok({ kind: "CheckedAddress", address })),
    getProductPrice: () => price.value,
    savePlacedOrder: (order, events) => {
      saved.push({ order, events });
      return Promise.resolve();
    },
  };
};

const createWorkflow = (productExists: boolean, unitPrice: number): PlaceOrderWorkflow =>
  placeOrder(createDependencies(productExists, unitPrice));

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

const withLines = (lines: readonly UnvalidatedOrderLine[], emailAddress = "taro@example.com"): UnvalidatedOrder => ({
  ...createOrder(emailAddress, "W1234", 1),
  lines,
});

const kinds = (events: readonly PlaceOrderEvent[]) => events.map((e) => e.kind);

const validationErrorOf = (fieldName: string) => ({
  ok: false,
  error: { kind: "Validation", error: expect.objectContaining({ fieldName }) },
});

describe("注文を受け付ける", () => {
  it("正しい注文ならイベントが2つ発行される（確認メールは別のワークフローが送る）（validOrderIsPlacedTest）", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "W1234", 2));
    expect(result.ok && kinds(result.value)).toEqual(["OrderPlaced", "BillableOrderPlaced"]);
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
    expect(result).toEqual(validationErrorOf("EmailAddress"));
  });

  it("存在しない製品なら検証エラーで、何も保存しない（unknownProductSavesNothingTest）", async () => {
    const saved: Saved[] = [];
    const result = await placeOrder(createDependencies(false, 10, saved))(createOrder("taro@example.com", "W1234", 2));
    expect(result).toEqual(validationErrorOf("ProductCode"));
    expect(saved).toEqual([]);
  });

  it("住所が実在しなければ検証エラー（unknownAddressIsValidationErrorTest）", async () => {
    const workflow = placeOrder({
      ...createDependencies(true, 10),
      checkAddressExists: () => Promise.resolve(err("AddressNotFound")),
    });
    expect(await workflow(createOrder("taro@example.com", "W1234", 2))).toEqual(validationErrorOf("Address"));
  });

  it("明細が1つもない注文は検証エラーで、何も保存しない（orderWithoutLinesSavesNothingTest）", async () => {
    const saved: Saved[] = [];
    const result = await placeOrder(createDependencies(true, 10, saved))(withLines([]));
    expect(result).toEqual(validationErrorOf("Lines"));
    expect(saved).toEqual([]);
  });

  it("明細があるかは、住所の確認の後、明細ごとの検証の前に確かめる", async () => {
    // 顧客情報や住所の誤りが先に返る
    expect(await createWorkflow(true, 10)(withLines([], "not-an-email"))).toEqual(validationErrorOf("EmailAddress"));
    const addressNotFound = placeOrder({
      ...createDependencies(true, 10),
      checkAddressExists: () => Promise.resolve(err("AddressNotFound")),
    });
    expect(await addressNotFound(withLines([]))).toEqual(validationErrorOf("Address"));
  });

  it("ウィジェットの数量が小数なら検証エラー", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "W1234", 1.5));
    expect(result).toEqual(validationErrorOf("Quantity"));
  });

  it("ギズモの数量が重さの範囲外（0.05kg 未満）なら検証エラー（gizmoUnderMinimumWeightIsValidationErrorTest）", async () => {
    const result = await createWorkflow(true, 10)(createOrder("taro@example.com", "G123", 0.04));
    expect(result).toEqual(validationErrorOf("Quantity"));
  });

  it("明細金額が上限を超えたら価格計算エラーで、何も保存しない（linePriceOverLimitIsPricingErrorTest）", async () => {
    const saved: Saved[] = [];
    const result = await placeOrder(createDependencies(true, 500, saved))(createOrder("taro@example.com", "W1234", 3));
    expect(result).toEqual({ ok: false, error: { kind: "Pricing", error: expect.anything() } });
    expect(saved).toEqual([]);
  });

  it("請求額が上限を超えたら価格計算エラー（billingAmountOverLimitIsPricingErrorTest）", async () => {
    // 明細金額 1000（上限ちょうど）を11行。請求額 11000 は上限 10000 を超える
    const lines = Array.from({ length: 11 }, (_, i) => ({ orderLineId: `LINE-${i + 1}`, productCode: "W1234", quantity: 100 }));
    const result = await createWorkflow(true, 10)(withLines(lines));
    expect(result).toEqual({ ok: false, error: { kind: "Pricing", error: expect.anything() } });
  });

  it("受け付けた注文は引き当て待ちとして、他に知らせるイベントと一緒に保存される", async () => {
    const saved: Saved[] = [];
    const result = await placeOrder(createDependencies(true, 10, saved))(createOrder("taro@example.com", "W1234", 2));
    expect(result.ok).toBe(true);
    expect(saved).toHaveLength(1);
    expect(saved[0]?.order.kind).toBe("PendingStock");
    expect(kinds(saved[0]?.events ?? [])).toEqual(["OrderPlaced", "BillableOrderPlaced"]);
  });

  it("検証エラーなら何も保存しない", async () => {
    const saved: Saved[] = [];
    await placeOrder(createDependencies(true, 10, saved))(createOrder("not-an-email", "W1234", 2));
    expect(saved).toEqual([]);
  });

  it("保存に失敗したらインフラの障害として reject で伝わる", async () => {
    const workflow = placeOrder({
      ...createDependencies(true, 10),
      savePlacedOrder: () => Promise.reject(new Error("DB に接続できません")),
    });
    await expect(workflow(createOrder("taro@example.com", "W1234", 2))).rejects.toThrow("DB に接続できません");
  });

  it("請求額が0ならBillableOrderPlacedは発行されない（zeroAmountOrderHasNoBillableEventTest）", async () => {
    const result = await createWorkflow(true, 0)(createOrder("taro@example.com", "W1234", 1));
    expect(result.ok && kinds(result.value)).toEqual(["OrderPlaced"]);
  });
});
