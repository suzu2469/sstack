// 流れは docs/workflows/reserve-stock.md（ワークフローの文書）、守る性質は docs/workflows/reserve-stock.qnt（形式仕様）。型より先にそちらを読む。
using Inventory.Domain.Common;
using SharedKernel;

namespace Inventory.Domain.ReserveStock;

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// 読み込み（今の在庫）→ 判断（引き当てるか）→ 保存（引き当て後の在庫とイベント）までをワークフローが行う（ルール7）。
// =====================================================================

// ---- 入力 ----
public sealed record UnvalidatedReservationLine(string? ProductCode, decimal Quantity);

public sealed record ReserveStockCommand(string? OrderId, IReadOnlyList<UnvalidatedReservationLine> Lines);

// ---- 出力: イベント ----
public sealed record ReservationLine(StockProductCode ProductCode, ReservationQuantity Quantity);

/// <summary>引き当てた。明細は1つ以上</summary>
public sealed record StockReserved(OrderReference Order, NonEmptyList<ReservationLine> Lines);

public sealed record StockReservationFailed(OrderReference Order, IReadOnlyList<StockProductCode> ShortProducts);

public union ReserveStockEvent(StockReserved, StockReservationFailed);

/// <summary>ある製品の在庫数</summary>
public sealed record StockLevel(StockProductCode ProductCode, StockQuantity Quantity);

// ---- 依存（I/O） ----

/// <summary>製品の今の在庫数を読み込む</summary>
public delegate Task<StockQuantity> GetAvailableStock(StockProductCode productCode);

/// <summary>
/// 引き当て後の在庫数と、他のコンテキストに知らせるイベントを、まとめて保存する。
/// 引き当てなかったとき（在庫が足りなかったとき）は、在庫数は空でイベントだけを保存する。
/// 全部保存されるか、何も保存されないかのどちらか（Infrastructure がトランザクションとアウトボックスで実装する）。
/// </summary>
public delegate Task SaveStockReservation(IReadOnlyList<StockLevel> stock, ReserveStockEvent reserveEvent);

// ---- ワークフロー本体 ----
public delegate Task<Result<ReserveStockEvent, ValidationError>> ReserveStockWorkflow(ReserveStockCommand command);
