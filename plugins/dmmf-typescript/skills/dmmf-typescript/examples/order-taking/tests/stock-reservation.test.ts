import { describe, expect, it } from "vitest";
import { StockProductCode, StockQuantity } from "../src/inventory/domain/common/simple-types";
import { reserveStock, type ReserveStockCommand } from "../src/inventory/domain/reserve-stock";
import { ok, type Result } from "../src/lib/result";
import { applyStockReservation } from "../src/ordering/domain/apply-stock-reservation";
import type { PricedOrder } from "../src/ordering/domain/common/order-lifecycle";
import { Price, ProductCode } from "../src/ordering/domain/common/simple-types";
import { placeOrder } from "../src/ordering/domain/place-order";

// 在庫の引き当て（在庫コンテキスト）と、その結果の反映（注文コンテキスト）のワークフローのテスト

const orFail = <T, E>(result: Result<T, E>): T => {
  if (!result.ok) throw new Error(`テストデータが不正です: ${JSON.stringify(result.error)}`);
  return result.value;
};

describe("在庫: ReserveStock", () => {
  const workflow = (stock: Readonly<Record<string, number>>) =>
    reserveStock((code) => orFail(StockQuantity.create("Stock", stock[StockProductCode.value(code)] ?? 0)));

  const command = (lines: ReadonlyArray<readonly [string, number]>): ReserveStockCommand => ({
    orderId: "ORDER-1",
    lines: lines.map(([productCode, quantity]) => ({ productCode, quantity })),
  });

  it("在庫が足りれば引き当てる", () => {
    expect(orFail(workflow({ W1234: 10 })(command([["W1234", 10]]))).kind).toBe("StockReserved");
  });

  it("同じ製品の数量は合計して判定し、足りなければ1つも引き当てない", () => {
    const reserveEvent = orFail(
      workflow({ W1234: 10, G123: 100 })(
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
  });
});

describe("注文: ApplyStockReservation", () => {
  // 状態遷移のテストなので、PlaceOrder ワークフローを通して価格計算済みの注文を作る
  const createPricedOrder = async (): Promise<PricedOrder> => {
    const price = orFail(Price.create("Price", 10));
    const events = orFail(
      await placeOrder({
        checkProductCodeExists: () => true,
        checkAddressExists: (address) => Promise.resolve(ok({ kind: "CheckedAddress", address })),
        getProductPrice: () => price,
        createOrderAcknowledgmentLetter: () => ({ kind: "HtmlString", html: "" }),
        sendOrderAcknowledgment: () => Promise.resolve("Sent"),
      })({
        orderId: "ORDER-1",
        customerInfo: { firstName: "太郎", lastName: "山田", emailAddress: "taro@example.com" },
        shippingAddress: { addressLine1: "千代田1-1", addressLine2: "", city: "千代田区", zipCode: "100-0001" },
        billingAddress: { addressLine1: "千代田1-1", addressLine2: "", city: "千代田区", zipCode: "100-0001" },
        lines: [{ orderLineId: "LINE-1", productCode: "W1234", quantity: 2 }],
      }),
    );
    const placed = events[0];
    if (placed?.kind !== "OrderPlaced") throw new Error("最初のイベントは OrderPlaced のはずです");
    return placed.order;
  };

  it("引き当て待ちの注文は、在庫が引き当てられたら確定する", async () => {
    const order = await createPricedOrder();
    const result = applyStockReservation({
      currentState: { kind: "PendingStock", order },
      outcome: { kind: "StockWasReserved", orderId: order.orderId },
    });
    expect(orFail(result).kind).toBe("OrderConfirmed");
  });

  it("引き当て待ちの注文は、在庫が足りなければ取り消す", async () => {
    const order = await createPricedOrder();
    const shortProduct = orFail(ProductCode.create("ProductCode", "W1234"));
    const result = applyStockReservation({
      currentState: { kind: "PendingStock", order },
      outcome: { kind: "StockWasShort", orderId: order.orderId, shortProducts: [shortProduct] },
    });
    expect(orFail(result)).toMatchObject({ kind: "OrderCancelled", shortProducts: [shortProduct] });
  });

  it("確定済みの注文には反映しない", async () => {
    const order = await createPricedOrder();
    const result = applyStockReservation({
      currentState: { kind: "Confirmed", order },
      outcome: { kind: "StockWasReserved", orderId: order.orderId },
    });
    expect(result).toMatchObject({ ok: false, error: { kind: "OrderAlreadyResolved" } });
  });
});
