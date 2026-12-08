// 流れは docs/workflows/acknowledge-order.md（ワークフローの文書）、守る性質は docs/workflows/acknowledge-order.qnt（形式仕様）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { FindOrder, PricedOrder } from "../common/order-lifecycle";
import type { EmailAddress, OrderId } from "../common/simple-types";

// =====================================================================
// 「確認メールを送る」ワークフロー（コマンド）
// 注文を受け付けたこと（OrderPlaced）を、アウトボックス経由で受け取って動く。
// 本の PlaceOrder では最後のステップだったが、メール送信は外の世界への副作用で、注文の保存と同じトランザクションに入れられない。
// そこで、保存（コミット）が済んでから動く別のワークフローに分けた（本の「長く続くワークフローは、外の世界を待つところで分ける」）。
//
// 外部への副作用を含むので、このワークフローはトランザクションで包まない。
// 2回目の送信は、業務の記録（この注文に確認メールを送ったか）で防ぐ。
// =====================================================================

// ---- 入力 ----
export type AcknowledgeOrderCommand = { readonly orderId: OrderId };

// ---- 出力 ----
export type OrderAcknowledgmentSent = {
  readonly orderId: OrderId;
  readonly emailAddress: EmailAddress;
};

export type AcknowledgeOrderResult =
  /** 確認メールを送った */
  | { readonly kind: "AcknowledgmentSent"; readonly acknowledgment: OrderAcknowledgmentSent }
  /** すでに送ってあるので送らなかった（同じイベントが2回届いた場合など） */
  | { readonly kind: "AlreadyAcknowledged" }
  /** 送信サービスが受け付けなかった（本と同じく、注文の失敗にはしない）。何も保存せず、受け取るハンドラーが「あとで送り直す」と答える */
  | { readonly kind: "NotSent" };

// ---- エラー ----
export type AcknowledgeOrderError = { readonly kind: "OrderNotFound"; readonly orderId: OrderId };

// ---- 依存（I/O） ----
export type HtmlString = { readonly kind: "HtmlString"; readonly html: string };

export type OrderAcknowledgment = {
  readonly emailAddress: EmailAddress;
  readonly letter: HtmlString;
};

export type CreateOrderAcknowledgmentLetter = (order: PricedOrder) => HtmlString;

export type SendResult = "Sent" | "NotSent";

export type SendOrderAcknowledgment = (acknowledgment: OrderAcknowledgment) => Promise<SendResult>;

/** この注文に確認メールを送ったか */
export type WasAcknowledged = (orderId: OrderId) => Promise<boolean>;

/** 確認メールを送ったことと、他のコンテキストに知らせるイベントを、まとめて保存する */
export type SaveAcknowledgment = (acknowledgment: OrderAcknowledgmentSent) => Promise<void>;

export type AcknowledgeOrderDependencies = {
  readonly findOrder: FindOrder;
  readonly wasAcknowledged: WasAcknowledged;
  readonly createOrderAcknowledgmentLetter: CreateOrderAcknowledgmentLetter;
  readonly sendOrderAcknowledgment: SendOrderAcknowledgment;
  readonly saveAcknowledgment: SaveAcknowledgment;
};

// ---- ワークフロー本体 ----
// 読み込み（注文、送ったかどうか）→ 判断 → 送信 → 保存（送ったことの記録）
export type AcknowledgeOrderWorkflow = (
  command: AcknowledgeOrderCommand,
) => Promise<Result<AcknowledgeOrderResult, AcknowledgeOrderError>>;
