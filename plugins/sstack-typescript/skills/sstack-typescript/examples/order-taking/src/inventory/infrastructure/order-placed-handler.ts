import { handlerFor, receiveOnce, type MessageHandler } from "../../messaging/outbox";
import type { OrderingEventDto, OrderPlacedDto } from "../../ordering/contracts";
import type { ReserveStockCommand, ReserveStockWorkflow } from "../domain/reserve-stock";
import type { InventoryDatabase, InventoryTransaction } from "./inventory-database";

// 注文コンテキストの OrderPlaced イベントを受けて、在庫を引き当てるワークフローを呼ぶ（ルール15）。
// ここでするのは、腐敗防止層での変換・トランザクションの開始・重複配信の除外・ワークフローの呼び出しだけ。

// 腐敗防止層（ルール12）: 注文の公開契約 → 在庫の言葉のコマンド
const toCommand = (orderPlaced: OrderPlacedDto): ReserveStockCommand => ({
  orderId: orderPlaced.orderId,
  lines: orderPlaced.lines.map((line) => ({ productCode: line.productCode, quantity: line.quantity })),
});

/** トランザクションごとに、そのトランザクションを使う依存を渡してワークフローを組み立てる関数 */
export type ReserveStockIn = (tx: InventoryTransaction) => ReserveStockWorkflow;

export const createOrderPlacedHandler = (
  database: InventoryDatabase,
  reserveStockIn: ReserveStockIn,
  log: (message: string) => void,
): MessageHandler =>
  handlerFor<OrderingEventDto>()("OrderPlaced", async (messageId, orderPlaced) => {
    await database.transaction((tx) =>
      // 処理済みのメッセージ（確認メールの送り直しで、もう一度届いた OrderPlaced など）は捨てる
      receiveOnce(tx, messageId, async () => {
        const result = await reserveStockIn(tx)(toCommand(orderPlaced));
        // ドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す
        //（本番ではデッドレターに送って調査する）。例外だけがトランザクションごと取り消され、もう一度配信される。
        if (!result.ok) log(`引き当てできない注文データです: ${orderPlaced.orderId} ${result.error.message}`);
      }),
    );
    return "Handled";
  });
