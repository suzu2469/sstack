import type { InventoryEventDto } from "../../../inventory/contracts";
import { handlerFor, type MessageHandler } from "../../../messaging/outbox";
import type { OrderingEventDto } from "../../contracts";
import type { OrderState } from "../../domain/common/order-lifecycle";
import { OrderId, ProductCode } from "../../domain/common/simple-types";
import type {
  ApplyStockReservationEvent,
  ApplyStockReservationWorkflow,
  StockReservationOutcome,
} from "../../domain/apply-stock-reservation";
import type { OrderingDatabase } from "../ordering-database";
import { fromFailed, fromReserved } from "./inventory-adapter";

// 在庫コンテキストのイベントを受けて、注文を確定・取り消しする（ルール15）。
// 読み込み → 純粋なワークフロー → 書き込み（注文の新しい状態・公開イベント・処理済みの記録を1つのトランザクションで）。

const newState = (applied: ApplyStockReservationEvent): OrderState => {
  switch (applied.kind) {
    case "OrderConfirmed":
      return { kind: "Confirmed", order: applied.order };
    case "OrderCancelled":
      return { kind: "Cancelled", order: applied.order, shortProducts: applied.shortProducts };
  }
};

const toContract = (applied: ApplyStockReservationEvent): OrderingEventDto => {
  switch (applied.kind) {
    case "OrderConfirmed":
      return { type: "OrderConfirmed", data: { orderId: OrderId.value(applied.order.orderId) } };
    case "OrderCancelled":
      return {
        type: "OrderCancelled",
        data: {
          orderId: OrderId.value(applied.order.orderId),
          shortProductCodes: applied.shortProducts.map(ProductCode.value),
        },
      };
  }
};

const apply = (
  database: OrderingDatabase,
  applyStockReservation: ApplyStockReservationWorkflow,
  messageId: string,
  orderId: string,
  outcome: StockReservationOutcome,
): Promise<void> => {
  // 同じメッセージが2回届いても、2回反映しない（冪等）
  if (database.isProcessed(messageId)) return Promise.resolve();

  // 注文はアウトボックスより先に（同じトランザクションで）保存されているので、必ず見つかる
  const currentState = database.findOrder(orderId);
  if (currentState === undefined) return Promise.reject(new Error(`注文 ${orderId} が見つかりません`));

  const result = applyStockReservation({ currentState, outcome });
  database.commit(
    result.ok
      ? [
          { kind: "MarkProcessed", messageId },
          { kind: "SaveOrder", order: newState(result.value) },
          { kind: "AddToOutbox", event: toContract(result.value) },
        ]
      : // すでに確定・取り消し済み。重複配信などで起こりうるので、処理済みにして何もしない
        [{ kind: "MarkProcessed", messageId }],
  );
  return Promise.resolve();
};

export const createStockReservationHandlers = (
  database: OrderingDatabase,
  applyStockReservation: ApplyStockReservationWorkflow,
): readonly MessageHandler[] => {
  const on = handlerFor<InventoryEventDto>();
  return [
    // 在庫が引き当てられた → 注文を確定する
    on("StockReserved", (messageId, reserved) =>
      apply(database, applyStockReservation, messageId, reserved.orderId, fromReserved(reserved)),
    ),
    // 在庫が足りなかった → 注文を取り消す
    on("StockReservationFailed", (messageId, failed) =>
      apply(database, applyStockReservation, messageId, failed.orderId, fromFailed(failed)),
    ),
  ];
};
