import { ok, traverse, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import { OrderReference, StockProductCode, StockQuantity } from "../common/simple-types";
import type {
  GetAvailableStock,
  ReservationLine,
  ReserveStockEvent,
  ReserveStockWorkflow,
  UnvalidatedReservationLine,
} from "./public-types";

// Validate → 製品ごとに必要な数量を合計 → 足りない製品があれば失敗、なければ引き当て

const toReservationLine = (line: UnvalidatedReservationLine): Result<ReservationLine, ValidationError> => {
  const productCode = StockProductCode.create("ProductCode", line.productCode);
  if (!productCode.ok) return productCode;
  const quantity = StockQuantity.create("Quantity", line.quantity);
  if (!quantity.ok) return quantity;
  return ok({ productCode: productCode.value, quantity: quantity.value });
};

// 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
const decide = (
  getAvailableStock: GetAvailableStock,
  order: OrderReference,
  lines: readonly ReservationLine[],
): ReserveStockEvent => {
  const productCodes = [...new Set(lines.map((line) => line.productCode))];
  const shortProducts = productCodes.filter((productCode) => {
    const required = StockQuantity.sum(
      lines.filter((line) => line.productCode === productCode).map((line) => line.quantity),
    );
    return StockQuantity.isShortOf(required, getAvailableStock(productCode));
  });

  return shortProducts.length === 0
    ? { kind: "StockReserved", order, lines }
    : { kind: "StockReservationFailed", order, shortProducts };
};

export const reserveStock =
  (getAvailableStock: GetAvailableStock): ReserveStockWorkflow =>
  (command) => {
    const order = OrderReference.create("OrderId", command.orderId);
    if (!order.ok) return order;
    const lines = traverse(command.lines, toReservationLine);
    if (!lines.ok) return lines;
    return ok(decide(getAvailableStock, order.value, lines.value));
  };
