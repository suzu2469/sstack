import { handlerFor, type HandlerOutcome, type MessageHandler } from "../../../messaging/outbox";
import type { OrderingEventDto } from "../../contracts";
import type { AcknowledgeOrderResult, AcknowledgeOrderWorkflow } from "../../domain/acknowledge-order";
import { OrderId } from "../../domain/common/simple-types";

// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
// ここでするのは、DTO の変換・ワークフローの呼び出し・結果を配信への答え（HandlerOutcome）に読み替えることだけ。
//
// 他のハンドラーと違い、トランザクションで包まない（receiveOnce も使わない）。
// メール送信はトランザクションに入れられないので、包むとコミットの前に送ってしまうことがある。
// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。
//
// 送信サービスが受け付けなかったとき（NotSent）は「あとで送り直す」と答える。アウトボックスの配信は OrderPlaced を
// 配信済みにせず、次の回の配信でもう一度届ける（docs/workflows/acknowledge-order.md の「決めたこと」）。

/** ワークフローの結果 → 配信への答え */
const toHandlerOutcome = (result: AcknowledgeOrderResult): HandlerOutcome => {
  switch (result.kind) {
    case "AcknowledgmentSent":
    case "AlreadyAcknowledged":
      return "Handled";
    case "NotSent":
      return "RetryLater";
  }
};

export const createOrderPlacedHandler = (
  acknowledgeOrder: AcknowledgeOrderWorkflow,
  log: (message: string) => void,
): MessageHandler =>
  handlerFor<OrderingEventDto>()("OrderPlaced", async (_messageId, orderPlaced) => {
    // 自分が保存した注文の ID なので、ここでの失敗はプログラミングエラー（例外でよい）
    const orderId = OrderId.create("OrderId", orderPlaced.orderId);
    if (!orderId.ok) throw new Error(`想定外の注文 ID です: ${orderPlaced.orderId}`);

    const result = await acknowledgeOrder({ orderId: orderId.value });
    // 注文が見つからない（OrderNotFound）は、送り直しても結果が変わらないので、記録だけ残して終える
    if (!result.ok) {
      log(`確認メールを送れませんでした: ${result.error.kind} ${orderPlaced.orderId}`);
      return "Handled";
    }
    if (result.value.kind === "NotSent") log(`確認メールを送信サービスが受け付けませんでした。あとで送り直します: ${orderPlaced.orderId}`);
    return toHandlerOutcome(result.value);
  });
