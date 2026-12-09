// 流れは docs/workflows/apply-stock-reservation.md（ワークフローの文書）、守る性質は docs/workflows/apply-stock-reservation.qnt（形式仕様）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { CancelledOrder, ConfirmedOrder, FindOrder, PricedOrder } from "../common/order-lifecycle";
import type { OrderId, ProductCode } from "../common/simple-types";

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// 読み込み（注文の今の状態）→ 判断（確定か取り消しか）→ 保存 までをワークフローが行う（ルール7）。
// =====================================================================

// ---- 入力 ----
export type StockReservationOutcome =
  | { readonly kind: "StockWasReserved"; readonly orderId: OrderId }
  | { readonly kind: "StockWasShort"; readonly orderId: OrderId; readonly shortProducts: readonly ProductCode[] };

// ---- 出力: イベント ----
export type ApplyStockReservationEvent =
  | { readonly kind: "OrderConfirmed"; readonly order: PricedOrder }
  | { readonly kind: "OrderCancelled"; readonly order: PricedOrder; readonly shortProducts: readonly ProductCode[] };

// ---- エラー ----
export type ApplyStockReservationError =
  /** 注文が見つからない */
  | { readonly kind: "OrderNotFound"; readonly orderId: OrderId }
  /** すでに確定・取り消し済みの注文に結果が届いた（同じ注文に結果が2回届いた場合など） */
  | { readonly kind: "OrderAlreadyResolved"; readonly orderId: OrderId };

// ---- 依存（I/O） ----

/**
 * 確定・取り消しした注文と、他のコンテキストに知らせるイベントを、まとめて保存する。
 * 全部保存されるか、何も保存されないかのどちらか（infrastructure がトランザクションとアウトボックスで実装する）。
 */
export type SaveResolvedOrder = (
  order: ConfirmedOrder | CancelledOrder,
  event: ApplyStockReservationEvent,
) => Promise<void>;

export type ApplyStockReservationDependencies = {
  readonly findOrder: FindOrder;
  readonly saveResolvedOrder: SaveResolvedOrder;
};

// ---- ワークフロー本体 ----
export type ApplyStockReservationWorkflow = (
  outcome: StockReservationOutcome,
) => Promise<Result<ApplyStockReservationEvent, ApplyStockReservationError>>;
