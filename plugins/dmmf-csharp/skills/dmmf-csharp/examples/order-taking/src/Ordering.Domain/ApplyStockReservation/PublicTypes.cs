using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.ApplyStockReservation;

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（Infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// =====================================================================

// ---- 入力 ----
public sealed record StockWasReserved(OrderId OrderId);
public sealed record StockWasShort(OrderId OrderId, IReadOnlyList<ProductCode> ShortProducts);
public union StockReservationOutcome(StockWasReserved, StockWasShort);

/// <summary>現在の注文の状態は、ワークフローの外で読み込んで値として渡す（読み込み → 純粋な処理 → 書き込み）</summary>
public sealed record ApplyStockReservationCommand(OrderState CurrentState, StockReservationOutcome Outcome);

// ---- 出力: イベント（新しい状態を持つ） ----
public sealed record OrderConfirmed(ConfirmedOrder Order);
public sealed record OrderCancelled(CancelledOrder Order);
public union ApplyStockReservationEvent(OrderConfirmed, OrderCancelled);

// ---- エラー ----
/// <summary>すでに確定・取り消し済みの注文に結果が届いた（同じイベントの重複配信など）</summary>
public sealed record OrderAlreadyResolved(OrderId OrderId);

// ---- ワークフロー本体 ----
public delegate Result<ApplyStockReservationEvent, OrderAlreadyResolved> ApplyStockReservationWorkflow(
    ApplyStockReservationCommand command);
