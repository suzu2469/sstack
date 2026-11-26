namespace Ordering.Domain.ApplyStockReservation

open Ordering.Domain.Common

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（Infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// =====================================================================

// ---- 入力 ----
type StockReservationOutcome =
    | StockWasReserved of OrderId
    | StockWasShort of OrderId * shortProducts: ProductCode list

/// 現在の注文の状態は、ワークフローの外で読み込んで値として渡す（読み込み → 純粋な処理 → 書き込み）
type ApplyStockReservationCommand =
    { CurrentState: OrderState
      Outcome: StockReservationOutcome }

// ---- 出力: イベント ----
type ApplyStockReservationEvent =
    | OrderConfirmed of PricedOrder
    | OrderCancelled of PricedOrder * shortProducts: ProductCode list

// ---- エラー ----
/// すでに確定・取り消し済みの注文に結果が届いた（同じイベントの重複配信など）
type OrderAlreadyResolved = OrderAlreadyResolved of OrderId

// ---- ワークフロー本体 ----
type ApplyStockReservationWorkflow =
    ApplyStockReservationCommand -> Result<ApplyStockReservationEvent, OrderAlreadyResolved>
