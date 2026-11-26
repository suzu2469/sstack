import type { Result } from "../../../lib/result";
import type { OrderState, PricedOrder } from "../common/order-lifecycle";
import type { OrderId, ProductCode } from "../common/simple-types";

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// =====================================================================

// ---- 入力 ----
export type StockReservationOutcome =
  | { readonly kind: "StockWasReserved"; readonly orderId: OrderId }
  | { readonly kind: "StockWasShort"; readonly orderId: OrderId; readonly shortProducts: readonly ProductCode[] };

/** 現在の注文の状態は、ワークフローの外で読み込んで値として渡す（読み込み → 純粋な処理 → 書き込み） */
export type ApplyStockReservationCommand = {
  readonly currentState: OrderState;
  readonly outcome: StockReservationOutcome;
};

// ---- 出力: イベント ----
export type ApplyStockReservationEvent =
  | { readonly kind: "OrderConfirmed"; readonly order: PricedOrder }
  | { readonly kind: "OrderCancelled"; readonly order: PricedOrder; readonly shortProducts: readonly ProductCode[] };

// ---- エラー ----
/** すでに確定・取り消し済みの注文に結果が届いた（同じイベントの重複配信など） */
export type OrderAlreadyResolved = { readonly kind: "OrderAlreadyResolved"; readonly orderId: OrderId };

// ---- ワークフロー本体 ----
export type ApplyStockReservationWorkflow = (
  command: ApplyStockReservationCommand,
) => Result<ApplyStockReservationEvent, OrderAlreadyResolved>;
