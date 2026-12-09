import { isNonEmpty, type NonEmptyArray } from "../../../lib/non-empty-array";
import { err, ok, traverseNonEmpty, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import {
  OrderReference,
  RequiredQuantity,
  ReservationQuantity,
  StockProductCode,
  StockQuantity,
} from "../common/simple-types";
import type {
  ReservationLine,
  ReserveStockCommand,
  ReserveStockDependencies,
  ReserveStockEvent,
  ReserveStockWorkflow,
  StockLevel,
  UnvalidatedReservationLine,
} from "./public-types";

// ステップ1 コマンドを検証する（validateCommand）→ 2 製品ごとに必要な数量を合計する（requiredByProduct）
// → 3 今の在庫数を読み込む → 4 判断する（decide。純粋関数）→ 5 保存する

/** 検証済みのコマンド（明細は1つ以上） */
type ValidatedCommand = { readonly order: OrderReference; readonly lines: NonEmptyArray<ReservationLine> };

/** 製品ごとの、引き当てに必要な数量 */
type Requirement = { readonly productCode: StockProductCode; readonly quantity: RequiredQuantity };

// 明細が1つもないコマンドは受け付けない（引き当てるものがないのに、引き当てたことにしない）
const ensureHasLines = (
  lines: readonly UnvalidatedReservationLine[],
): Result<NonEmptyArray<UnvalidatedReservationLine>, ValidationError> =>
  isNonEmpty(lines) ? ok(lines) : err({ fieldName: "Lines", message: "引き当てる明細が1つもありません" });

// 明細ごとに、製品コードの形式と、引き当てる数量（0 より大きく 1000000 以下）を検証する
const toReservationLine = (line: UnvalidatedReservationLine): Result<ReservationLine, ValidationError> => {
  const productCode = StockProductCode.create("ProductCode", line.productCode);
  if (!productCode.ok) return productCode;
  const quantity = ReservationQuantity.create("Quantity", line.quantity);
  if (!quantity.ok) return quantity;
  return ok({ productCode: productCode.value, quantity: quantity.value });
};

/** ステップ1: コマンドを検証する（注文 ID → 明細が1つ以上あるか → 明細ごとの製品コードと数量）。最初の検証エラーで終わる */
const validateCommand = (command: ReserveStockCommand): Result<ValidatedCommand, ValidationError> => {
  const order = OrderReference.create("OrderId", command.orderId);
  if (!order.ok) return order;
  const unvalidatedLines = ensureHasLines(command.lines);
  if (!unvalidatedLines.ok) return unvalidatedLines;
  const lines = traverseNonEmpty(unvalidatedLines.value, toReservationLine);
  if (!lines.ok) return lines;
  return ok({ order: order.value, lines: lines.value });
};

/** 必要な数量のリストに、明細を1つ足す（同じ製品があれば、その数量に足す） */
const addRequired = (required: readonly Requirement[], line: ReservationLine): readonly Requirement[] =>
  required.some((need) => need.productCode === line.productCode)
    ? required.map((need) =>
        need.productCode === line.productCode
          ? { productCode: need.productCode, quantity: RequiredQuantity.add(need.quantity, line.quantity) }
          : need,
      )
    : [...required, { productCode: line.productCode, quantity: RequiredQuantity.of(line.quantity) }];

/** ステップ2: 製品ごとに、必要な数量を合計する（製品は最初に出てきた順） */
const requiredByProduct = (lines: NonEmptyArray<ReservationLine>): readonly Requirement[] =>
  lines.reduce<readonly Requirement[]>(addRequired, []);

type Decision = { readonly stock: readonly StockLevel[]; readonly event: ReserveStockEvent };

/**
 * ステップ4: 判断する。足りない製品が1つもなければ、引き当て後の在庫数 = 今の在庫数 − 必要な数量。
 * 業務ルール: 1つでも足りなければ、1つも引き当てない（一部だけの引き当てはしない）
 */
const decide = (
  order: OrderReference,
  lines: NonEmptyArray<ReservationLine>,
  required: readonly Requirement[],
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
    const validated = validateCommand(command);
    if (!validated.ok) return validated;

    const required = requiredByProduct(validated.value.lines);
    // ステップ3: 製品ごとに、今の在庫数を読み込む
    const available = await Promise.all(
      required.map(async (need) => ({
        productCode: need.productCode,
        quantity: await deps.getAvailableStock(need.productCode),
      })),
    );

    const decision = decide(validated.value.order, validated.value.lines, required, available);
    // ステップ5: 引き当て後の在庫数とイベントを保存する（足りなかったときはイベントだけ）
    await deps.saveStockReservation(decision.stock, decision.event);
    return ok(decision.event);
  };
