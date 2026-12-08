import type { InventoryEventDto } from "../../../inventory/contracts";
import { handlerFor, receiveOnce, type HandlerOutcome, type MessageHandler } from "../../../messaging/outbox";
import type { ApplyStockReservationWorkflow, StockReservationOutcome } from "../../domain/apply-stock-reservation";
import { OrderId } from "../../domain/common/simple-types";
import type { OrderingDatabase, OrderingTransaction } from "../ordering-database";
import { fromFailed, fromReserved } from "./inventory-adapter";

// 在庫コンテキストのイベントを受けて、ワークフローを呼ぶ（ルール15）。
// ここでするのは、腐敗防止層での変換・トランザクションの開始・重複配信の除外・ワークフローの呼び出しだけ。
// 確定するか取り消すかの判断も、保存も、ワークフローが行う。

/** トランザクションごとに、そのトランザクションを使う依存を渡してワークフローを組み立てる関数 */
export type ApplyStockReservationIn = (tx: OrderingTransaction) => ApplyStockReservationWorkflow;

export const createStockReservationHandlers = (
  database: OrderingDatabase,
  applyStockReservationIn: ApplyStockReservationIn,
  log: (message: string) => void,
): readonly MessageHandler[] => {
  const receive = async (messageId: string, outcome: StockReservationOutcome): Promise<HandlerOutcome> => {
    await database.transaction((tx) =>
      receiveOnce(tx, messageId, async () => {
        const result = await applyStockReservationIn(tx)(outcome);
        // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。
        // 例外（インフラの障害）だけがトランザクションごと取り消され、もう一度配信される。
        if (!result.ok) log(`在庫の引き当て結果を反映しませんでした: ${result.error.kind} ${OrderId.value(result.error.orderId)}`);
      }),
    );
    return "Handled";
  };

  const on = handlerFor<InventoryEventDto>();
  return [
    on("StockReserved", (messageId, reserved) => receive(messageId, fromReserved(reserved))),
    on("StockReservationFailed", (messageId, failed) => receive(messageId, fromFailed(failed))),
  ];
};
