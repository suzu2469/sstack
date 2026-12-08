// 流れは docs/workflows/apply-stock-reservation.md（ワークフローの文書）、守る性質は docs/workflows/apply-stock-reservation.qnt（形式仕様）。型より先にそちらを読む。
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.ApplyStockReservation;

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（Infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// 読み込み（注文の今の状態）→ 判断（確定か取り消しか）→ 保存 までをワークフローが行う（ルール7）。
// =====================================================================

// ---- 入力 ----
public sealed record StockWasReserved(OrderId OrderId);
public sealed record StockWasShort(OrderId OrderId, IReadOnlyList<ProductCode> ShortProducts);

public union StockReservationOutcome(StockWasReserved, StockWasShort)
{
    public OrderId OrderId => this switch
    {
        StockWasReserved o => o.OrderId,
        StockWasShort o => o.OrderId,
        null => throw new System.Diagnostics.UnreachableException(),
    };
}

// ---- 出力: イベント（新しい状態を持つ） ----
public sealed record OrderConfirmed(ConfirmedOrder Order);
public sealed record OrderCancelled(CancelledOrder Order);
public union ApplyStockReservationEvent(OrderConfirmed, OrderCancelled);

// ---- エラー ----
/// <summary>注文が見つからない</summary>
public sealed record OrderNotFound(OrderId OrderId);

/// <summary>すでに確定・取り消し済みの注文に結果が届いた（同じ注文に結果が2回届いた場合など）</summary>
public sealed record OrderAlreadyResolved(OrderId OrderId);

public union ApplyStockReservationError(OrderNotFound, OrderAlreadyResolved);

// ---- 依存（I/O） ----

/// <summary>
/// 確定・取り消しした注文と、他のコンテキストに知らせるイベントを、まとめて保存する。
/// 全部保存されるか、何も保存されないかのどちらか（Infrastructure がトランザクションとアウトボックスで実装する）。
/// </summary>
public delegate Task SaveResolvedOrder(OrderState order, ApplyStockReservationEvent applied);

// ---- ワークフロー本体 ----
public delegate Task<Result<ApplyStockReservationEvent, ApplyStockReservationError>> ApplyStockReservationWorkflow(
    StockReservationOutcome outcome);
