import { handlerFor, type MessageHandler } from "../../messaging/outbox";
import type { OrderingEventDto, OrderPlacedDto } from "../../ordering/contracts";
import type { InventoryEventDto } from "../contracts";
import { OrderReference, StockProductCode, StockQuantity } from "../domain/common/simple-types";
import type { ReserveStockCommand, ReserveStockEvent, ReserveStockWorkflow } from "../domain/reserve-stock";
import type { InventoryChange, InventoryDatabase } from "./inventory-database";

// 注文コンテキストの OrderPlaced イベントを受けて在庫を引き当てる（ルール15）。
// 読み込み → 純粋なワークフロー → 書き込み（在庫の減算・アウトボックス・処理済みの記録を1つのトランザクションで）。

// 腐敗防止層: 注文の公開契約 → 在庫の言葉のコマンド
const toCommand = (orderPlaced: OrderPlacedDto): ReserveStockCommand => ({
  orderId: orderPlaced.orderId,
  lines: orderPlaced.lines.map((line) => ({ productCode: line.productCode, quantity: line.quantity })),
});

const toContract = (reserveEvent: ReserveStockEvent): InventoryEventDto => {
  switch (reserveEvent.kind) {
    case "StockReserved":
      return { type: "StockReserved", data: { orderId: OrderReference.value(reserveEvent.order) } };
    case "StockReservationFailed":
      return {
        type: "StockReservationFailed",
        data: {
          orderId: OrderReference.value(reserveEvent.order),
          shortProductCodes: reserveEvent.shortProducts.map(StockProductCode.value),
        },
      };
  }
};

const toChanges = (reserveEvent: ReserveStockEvent): readonly InventoryChange[] => {
  const decreases: readonly InventoryChange[] =
    reserveEvent.kind === "StockReserved"
      ? reserveEvent.lines.map((line) => ({
          kind: "DecreaseStock",
          productCode: StockProductCode.value(line.productCode),
          quantity: StockQuantity.value(line.quantity),
        }))
      : [];
  return [...decreases, { kind: "AddToOutbox", event: toContract(reserveEvent) }];
};

export const createOrderPlacedHandler = (
  database: InventoryDatabase,
  reserveStock: ReserveStockWorkflow,
): MessageHandler =>
  handlerFor<OrderingEventDto>()("OrderPlaced", (messageId, orderPlaced) => {
    // 同じメッセージが2回届いても、2回引き当てない（冪等）
    if (database.isProcessed(messageId)) return Promise.resolve();

    const result = reserveStock(toCommand(orderPlaced));
    if (!result.ok) {
      // 注文側で検証済みのデータなので、ここに来るのはプログラミングエラー。本番ではデッドレターに送って調査する
      return Promise.reject(new Error(`引き当てできない注文データです: ${orderPlaced.orderId} ${result.error.message}`));
    }

    // 処理済みの記録も、在庫の減算・イベントの記録と同じトランザクションで
    database.commit([{ kind: "MarkProcessed", messageId }, ...toChanges(result.value)]);
    return Promise.resolve();
  });
