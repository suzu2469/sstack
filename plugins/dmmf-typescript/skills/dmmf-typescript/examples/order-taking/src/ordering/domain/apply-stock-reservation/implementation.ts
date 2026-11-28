import { err, ok, type Result } from "../../../lib/result";
import type { CancelledOrder, ConfirmedOrder, OrderState, PricedOrder } from "../common/order-lifecycle";
import type {
  ApplyStockReservationDependencies,
  ApplyStockReservationError,
  ApplyStockReservationEvent,
  ApplyStockReservationWorkflow,
  StockReservationOutcome,
} from "./public-types";

// 読み込み → 判断（純粋関数）→ 保存

type Resolution = { readonly newState: ConfirmedOrder | CancelledOrder; readonly event: ApplyStockReservationEvent };

// 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
const resolve = (
  currentState: OrderState,
  outcome: StockReservationOutcome,
): Result<Resolution, ApplyStockReservationError> => {
  switch (currentState.kind) {
    case "PendingStock":
      return ok(decide(currentState.order, outcome));
    case "Confirmed":
    case "Cancelled":
      return err({ kind: "OrderAlreadyResolved", orderId: currentState.order.orderId });
  }
};

const decide = (order: PricedOrder, outcome: StockReservationOutcome): Resolution => {
  switch (outcome.kind) {
    case "StockWasReserved":
      return { newState: { kind: "Confirmed", order }, event: { kind: "OrderConfirmed", order } };
    case "StockWasShort":
      return {
        newState: { kind: "Cancelled", order, shortProducts: outcome.shortProducts },
        event: { kind: "OrderCancelled", order, shortProducts: outcome.shortProducts },
      };
  }
};

export const applyStockReservation =
  (deps: ApplyStockReservationDependencies): ApplyStockReservationWorkflow =>
  async (outcome) => {
    const currentState = await deps.findOrder(outcome.orderId);
    if (currentState === undefined) return err({ kind: "OrderNotFound", orderId: outcome.orderId });

    const resolution = resolve(currentState, outcome);
    if (!resolution.ok) return resolution;

    await deps.saveResolvedOrder(resolution.value.newState, resolution.value.event);
    return ok(resolution.value.event);
  };
