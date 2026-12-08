// 流れは docs/workflows/apply-stock-reservation.md（ワークフローの文書）、守る性質は docs/workflows/apply-stock-reservation.qnt（形式仕様）。型より先にそちらを読む。
namespace Ordering.Domain.ApplyStockReservation

open Ordering.Domain.Common

// =====================================================================
// 「在庫の引き当て結果を注文に反映する」ワークフロー（コマンド）
// 在庫コンテキストのイベントを受けて動く（ルール15）。
// 在庫のイベントは腐敗防止層（Infrastructure）で、注文の言葉（StockReservationOutcome）に変換されてから届く。
// 読み込み（注文の今の状態）→ 判断（確定か取り消しか）→ 保存 までをワークフローが行う（ルール7）。
// =====================================================================

// ---- 入力 ----
type StockReservationOutcome =
    | StockWasReserved of OrderId
    | StockWasShort of OrderId * shortProducts: ProductCode list

module StockReservationOutcome =
    let orderId (outcome: StockReservationOutcome) : OrderId =
        match outcome with
        | StockWasReserved orderId
        | StockWasShort(orderId, _) -> orderId

// ---- 出力: イベント ----
type ApplyStockReservationEvent =
    | OrderConfirmed of PricedOrder
    | OrderCancelled of PricedOrder * shortProducts: ProductCode list

// ---- エラー ----
type ApplyStockReservationError =
    /// 注文が見つからない
    | OrderNotFound of OrderId
    /// すでに確定・取り消し済みの注文に結果が届いた（同じ注文に結果が2回届いた場合など）
    | OrderAlreadyResolved of OrderId

// ---- 依存（I/O） ----

/// 確定・取り消しした注文と、他のコンテキストに知らせるイベントを、まとめて保存する。
/// 全部保存されるか、何も保存されないかのどちらか（Infrastructure がトランザクションとアウトボックスで実装する）。
type SaveResolvedOrder = OrderState -> ApplyStockReservationEvent -> Async<unit>

// ---- ワークフロー本体 ----
type ApplyStockReservationWorkflow =
    StockReservationOutcome -> Async<Result<ApplyStockReservationEvent, ApplyStockReservationError>>
