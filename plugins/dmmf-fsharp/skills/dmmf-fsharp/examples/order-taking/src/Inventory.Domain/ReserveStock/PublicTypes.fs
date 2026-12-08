// 流れは docs/workflows/reserve-stock.md（ワークフローの文書）、守る性質は docs/workflows/reserve-stock.qnt（形式仕様）。型より先にそちらを読む。
namespace Inventory.Domain.ReserveStock

open SharedKernel
open Inventory.Domain.Common

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// 読み込み（今の在庫）→ 判断（引き当てるか）→ 保存（引き当て後の在庫とイベント）までをワークフローが行う（ルール7）。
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
      Quantity: ReservationQuantity }

/// 引き当てた（明細は1つ以上）/ 在庫が足りなかった（足りなかった製品は1つ以上）
type ReserveStockEvent =
    | StockReserved of order: OrderReference * lines: NonEmptyList<ReservationLine>
    | StockReservationFailed of order: OrderReference * shortProducts: StockProductCode list

/// ある製品の在庫数
type StockLevel =
    { ProductCode: StockProductCode
      Quantity: StockQuantity }

// ---- 依存（I/O） ----

/// 製品の今の在庫数を読み込む
type GetAvailableStock = StockProductCode -> Async<StockQuantity>

/// 引き当て後の在庫数と、他のコンテキストに知らせるイベントを、まとめて保存する。
/// 引き当てなかったとき（在庫が足りなかったとき）は、在庫数は空でイベントだけを保存する。
/// 全部保存されるか、何も保存されないかのどちらか（Infrastructure がトランザクションとアウトボックスで実装する）。
type SaveStockReservation = StockLevel list -> ReserveStockEvent -> Async<unit>

// ---- ワークフロー本体 ----
type ReserveStockWorkflow = ReserveStockCommand -> Async<Result<ReserveStockEvent, ValidationError>>
