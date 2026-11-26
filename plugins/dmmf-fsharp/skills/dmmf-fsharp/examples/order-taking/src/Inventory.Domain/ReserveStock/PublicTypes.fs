namespace Inventory.Domain.ReserveStock

open SharedKernel
open Inventory.Domain.Common

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// =====================================================================

// ---- 入力 ----
type UnvalidatedReservationLine =
    { ProductCode: string
      Quantity: decimal }

type ReserveStockCommand =
    { OrderId: string
      Lines: UnvalidatedReservationLine list }

// ---- 出力: イベント ----
type ReservationLine =
    { ProductCode: StockProductCode
      Quantity: StockQuantity }

type ReserveStockEvent =
    | StockReserved of order: OrderReference * lines: ReservationLine list
    | StockReservationFailed of order: OrderReference * shortProducts: StockProductCode list

// ---- 依存（読み込み） ----
type GetAvailableStock = StockProductCode -> StockQuantity

// ---- ワークフロー本体 ----
// 在庫の減算は、ワークフローの外（Infrastructure）でイベントを受けて、同じトランザクションで行う
type ReserveStockWorkflow = ReserveStockCommand -> Result<ReserveStockEvent, ValidationError>
