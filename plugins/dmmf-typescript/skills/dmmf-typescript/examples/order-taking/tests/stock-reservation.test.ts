import { describe, expect, it } from "vitest";
import { StockProductCode, StockQuantity } from "../src/inventory/domain/common/simple-types";
import {
  reserveStock,
  type ReserveStockCommand,
  type ReserveStockEvent,
  type StockLevel,
} from "../src/inventory/domain/reserve-stock";
import type { Result } from "../src/lib/result";
import { applyStockReservation, type ApplyStockReservationEvent } from "../src/ordering/domain/apply-stock-reservation";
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

// 在庫の引き当て（在庫コンテキスト）と、その結果の反映（注文コンテキスト）のワークフローのテスト。
// 読み込みと保存の依存は関数なので、メモリ上の値を読み、保存された内容を配列に記録して確かめる。

const orFail = <T, E>(result: Result<T, E>): T => {
  if (!result.ok) throw new Error(`テストデータが不正です: ${JSON.stringify(result.error)}`);
  return result.value;
};

describe("在庫: ReserveStock", () => {
  type Saved = { readonly stock: readonly StockLevel[]; readonly event: ReserveStockEvent };

  const workflow = (stock: Readonly<Record<string, number>>, saved: Saved[]) =>
    reserveStock({
      getAvailableStock: (code) =>
        Promise.resolve(orFail(StockQuantity.create("Stock", stock[StockProductCode.value(code)] ?? 0))),
      saveStockReservation: (levels, event) => {
        saved.push({ stock: levels, event });
        return Promise.resolve();
      },
    });

  const command = (lines: ReadonlyArray<readonly [string, number]>): ReserveStockCommand => ({
    orderId: "ORDER-1",
    lines: lines.map(([productCode, quantity]) => ({ productCode, quantity })),
  });

  const levels = (stock: readonly StockLevel[]) =>
    stock.map((level) => [StockProductCode.value(level.productCode), StockQuantity.value(level.quantity)]);

  it("在庫が足りれば引き当て、引き当て後の在庫とイベントを保存する", async () => {
    const saved: Saved[] = [];
    expect(orFail(await workflow({ W1234: 10 }, saved)(command([["W1234", 4]]))).kind).toBe("StockReserved");
    expect(saved).toHaveLength(1);
    expect(levels(saved[0]?.stock ?? [])).toEqual([["W1234", 6]]);
  });

  it("同じ製品の数量は合計して判定し、足りなければ1つも引き当てず、イベントだけを保存する", async () => {
    const saved: Saved[] = [];
    const reserveEvent = orFail(
      await workflow({ W1234: 10, G123: 100 }, saved)(
        command([
          ["W1234", 6],
          ["W1234", 6],
          ["G123", 1],
        ]),
      ),
    );
    expect(reserveEvent.kind).toBe("StockReservationFailed");
    if (reserveEvent.kind === "StockReservationFailed") {
      expect(reserveEvent.shortProducts.map(StockProductCode.value)).toEqual(["W1234"]);
    }
    expect(saved[0]?.stock).toEqual([]);
    expect(saved[0]?.event.kind).toBe("StockReservationFailed");
  });

  it("入力が不正なら何も保存しない", async () => {
    const saved: Saved[] = [];
    const result = await workflow({ W1234: 10 }, saved)(command([["X1", 1]]));
    expect(result.ok).toBe(false);
    expect(saved).toEqual([]);
  });
});

describe("注文: ApplyStockReservation", () => {
  type Saved = { readonly order: OrderState; readonly event: ApplyStockReservationEvent };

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
      name: {
        firstName: orFail(String50.create("FirstName", "太郎")),
        lastName: orFail(String50.create("LastName", "山田")),
      },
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

  const workflow = (current: OrderState | undefined, saved: Saved[]) =>
    applyStockReservation({
      findOrder: () => Promise.resolve(current),
      saveResolvedOrder: (order, event) => {
        saved.push({ order, event });
        return Promise.resolve();
      },
    });

  it("引き当て待ちの注文は、在庫が引き当てられたら確定として保存する", async () => {
    const saved: Saved[] = [];
    const result = await workflow({ kind: "PendingStock", order: pricedOrder }, saved)({ kind: "StockWasReserved", orderId });
    expect(orFail(result).kind).toBe("OrderConfirmed");
    expect(saved.map((s) => s.order.kind)).toEqual(["Confirmed"]);
  });

  it("引き当て待ちの注文は、在庫が足りなければ取り消しとして保存する", async () => {
    const saved: Saved[] = [];
    const result = await workflow({ kind: "PendingStock", order: pricedOrder }, saved)({
      kind: "StockWasShort",
      orderId,
      shortProducts: [productCode],
    });
    expect(orFail(result)).toMatchObject({ kind: "OrderCancelled", shortProducts: [productCode] });
    expect(saved[0]?.order).toMatchObject({ kind: "Cancelled", shortProducts: [productCode] });
  });

  it("確定済みの注文には反映せず、何も保存しない", async () => {
    const saved: Saved[] = [];
    const result = await workflow({ kind: "Confirmed", order: pricedOrder }, saved)({ kind: "StockWasReserved", orderId });
    expect(result).toMatchObject({ ok: false, error: { kind: "OrderAlreadyResolved" } });
    expect(saved).toEqual([]);
  });

  it("注文が見つからなければエラー", async () => {
    const result = await workflow(undefined, [])({ kind: "StockWasReserved", orderId });
    expect(result).toMatchObject({ ok: false, error: { kind: "OrderNotFound" } });
  });
});
