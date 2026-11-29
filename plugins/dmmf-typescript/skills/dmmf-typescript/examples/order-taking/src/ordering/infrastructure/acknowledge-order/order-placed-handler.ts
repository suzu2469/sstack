import { handlerFor, type MessageHandler } from "../../../messaging/outbox";
import type { OrderingEventDto } from "../../contracts";
import type { AcknowledgeOrderWorkflow } from "../../domain/acknowledge-order";
import { OrderId } from "../../domain/common/simple-types";

// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
// ここでするのは、DTO の変換とワークフローの呼び出しだけ。
//
// 他のハンドラーと違い、トランザクションで包まない（receiveOnce も使わない）。
// メール送信はトランザクションに入れられないので、包むとコミットの前に送ってしまうことがある。
// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。

export const createOrderPlacedHandler = (
  acknowledgeOrder: AcknowledgeOrderWorkflow,
  log: (message: string) => void,
): MessageHandler =>
  handlerFor<OrderingEventDto>()("OrderPlaced", async (_messageId, orderPlaced) => {
    // 自分が保存した注文の ID なので、ここでの失敗はプログラミングエラー（例外でよい）
    const orderId = OrderId.create("OrderId", orderPlaced.orderId);
    if (!orderId.ok) throw new Error(`想定外の注文 ID です: ${orderPlaced.orderId}`);

    const result = await acknowledgeOrder({ orderId: orderId.value });
    if (!result.ok) log(`確認メールを送れませんでした: ${result.error.kind} ${orderPlaced.orderId}`);
  });
