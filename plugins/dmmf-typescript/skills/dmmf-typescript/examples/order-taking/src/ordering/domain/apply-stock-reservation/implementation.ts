import { err, ok } from "../../../lib/result";
import type { PricedOrder } from "../common/order-lifecycle";
import type { ApplyStockReservationEvent, ApplyStockReservationWorkflow, StockReservationOutcome } from "./public-types";

// 業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める

const decide = (order: PricedOrder, outcome: StockReservationOutcome): ApplyStockReservationEvent => {
  switch (outcome.kind) {
    case "StockWasReserved":
      return { kind: "OrderConfirmed", order };
    case "StockWasShort":
      return { kind: "OrderCancelled", order, shortProducts: outcome.shortProducts };
  }
};

export const applyStockReservation: ApplyStockReservationWorkflow = ({ currentState, outcome }) => {
  switch (currentState.kind) {
    case "PendingStock":
      return ok(decide(currentState.order, outcome));
    case "Confirmed":
    case "Cancelled":
      return err({ kind: "OrderAlreadyResolved", orderId: currentState.order.orderId });
  }
};
