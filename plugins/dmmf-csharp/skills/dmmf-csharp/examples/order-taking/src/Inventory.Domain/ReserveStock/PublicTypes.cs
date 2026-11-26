using Inventory.Domain.Common;
using SharedKernel;

namespace Inventory.Domain.ReserveStock;

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// =====================================================================

// ---- 入力 ----
public sealed record UnvalidatedReservationLine(string? ProductCode, decimal Quantity);

public sealed record ReserveStockCommand(string? OrderId, IReadOnlyList<UnvalidatedReservationLine> Lines);

// ---- 出力: イベント ----
public sealed record ReservationLine(StockProductCode ProductCode, StockQuantity Quantity);

public sealed record StockReserved(OrderReference Order, IReadOnlyList<ReservationLine> Lines);

public sealed record StockReservationFailed(OrderReference Order, IReadOnlyList<StockProductCode> ShortProducts);

public union ReserveStockEvent(StockReserved, StockReservationFailed);

// ---- 依存（読み込み） ----
public delegate StockQuantity GetAvailableStock(StockProductCode productCode);

// ---- ワークフロー本体 ----
// 在庫の減算は、ワークフローの外（Infrastructure）でイベントを受けて、同じトランザクションで行う
public delegate Result<ReserveStockEvent, ValidationError> ReserveStockWorkflow(ReserveStockCommand command);
