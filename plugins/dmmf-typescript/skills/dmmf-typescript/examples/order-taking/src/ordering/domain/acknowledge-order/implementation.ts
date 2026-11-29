import { err, ok } from "../../../lib/result";
import type { AcknowledgeOrderDependencies, AcknowledgeOrderWorkflow, OrderAcknowledgmentSent } from "./public-types";

// 読み込み → 判断 → 送信 → 保存

export const acknowledgeOrder =
  (deps: AcknowledgeOrderDependencies): AcknowledgeOrderWorkflow =>
  async ({ orderId }) => {
    const state = await deps.findOrder(orderId);
    if (state === undefined) return err({ kind: "OrderNotFound", orderId });

    // 業務ルール: 確認メールは注文ごとに1回だけ送る
    if (await deps.wasAcknowledged(orderId)) return ok({ kind: "AlreadyAcknowledged" });

    // 確定・取り消しのどの状態でも、受け付けた注文の確認メールは送る
    const order = state.order;
    const sendResult = await deps.sendOrderAcknowledgment({
      emailAddress: order.customerInfo.emailAddress,
      letter: deps.createOrderAcknowledgmentLetter(order),
    });

    switch (sendResult) {
      case "Sent": {
        const acknowledgment: OrderAcknowledgmentSent = {
          orderId: order.orderId,
          emailAddress: order.customerInfo.emailAddress,
        };
        await deps.saveAcknowledgment(acknowledgment);
        return ok({ kind: "AcknowledgmentSent", acknowledgment });
      }
      case "NotSent":
        return ok({ kind: "NotSent" });
    }
  };
