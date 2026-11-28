import { ok, traverse, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import { OrderReference, StockProductCode, StockQuantity } from "../common/simple-types";
import type {
  ReservationLine,
  ReserveStockDependencies,
  ReserveStockEvent,
  ReserveStockWorkflow,
  StockLevel,
  UnvalidatedReservationLine,
} from "./public-types";

// Validate → 今の在庫を読み込む → 製品ごとに必要な数量を合計して判断（純粋関数）→ 保存

const toReservationLine = (line: UnvalidatedReservationLine): Result<ReservationLine, ValidationError> => {
  const productCode = StockProductCode.create("ProductCode", line.productCode);
  if (!productCode.ok) return productCode;
  const quantity = StockQuantity.create("Quantity", line.quantity);
  if (!quantity.ok) return quantity;
  return ok({ productCode: productCode.value, quantity: quantity.value });
};

/** 製品ごとに、必要な数量を合計する */
const requiredByProduct = (lines: readonly ReservationLine[]): readonly StockLevel[] =>
  [...new Set(lines.map((line) => line.productCode))].map((productCode) => ({
    productCode,
    quantity: StockQuantity.sum(lines.filter((line) => line.productCode === productCode).map((line) => line.quantity)),
  }));

type Decision = { readonly stock: readonly StockLevel[]; readonly event: ReserveStockEvent };

// 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
const decide = (
  order: OrderReference,
  lines: readonly ReservationLine[],
  required: readonly StockLevel[],
  available: readonly StockLevel[],
): Decision => {
  const availableOf = (productCode: StockProductCode): StockQuantity =>
    available.find((level) => level.productCode === productCode)?.quantity ?? StockQuantity.zero;

  const shortProducts = required
    .filter((need) => StockQuantity.isShortOf(need.quantity, availableOf(need.productCode)))
    .map((need) => need.productCode);

  return shortProducts.length === 0
    ? {
        stock: required.map((need) => ({
          productCode: need.productCode,
          quantity: StockQuantity.remainingAfter(availableOf(need.productCode), need.quantity),
        })),
        event: { kind: "StockReserved", order, lines },
      }
    : { stock: [], event: { kind: "StockReservationFailed", order, shortProducts } };
};

export const reserveStock =
  (deps: ReserveStockDependencies): ReserveStockWorkflow =>
  async (command) => {
    const order = OrderReference.create("OrderId", command.orderId);
    if (!order.ok) return order;
    const lines = traverse(command.lines, toReservationLine);
    if (!lines.ok) return lines;

    const required = requiredByProduct(lines.value);
    const available = await Promise.all(
      required.map(async (need) => ({
        productCode: need.productCode,
        quantity: await deps.getAvailableStock(need.productCode),
      })),
    );

    const decision = decide(order.value, lines.value, required, available);
    await deps.saveStockReservation(decision.stock, decision.event);
    return ok(decision.event);
  };
