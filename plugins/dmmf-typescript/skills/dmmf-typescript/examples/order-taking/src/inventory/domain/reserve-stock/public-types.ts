import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { OrderReference, StockProductCode, StockQuantity } from "../common/simple-types";

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// =====================================================================

// ---- 入力 ----
export type UnvalidatedReservationLine = { readonly productCode: string; readonly quantity: number };

export type ReserveStockCommand = {
  readonly orderId: string;
  readonly lines: readonly UnvalidatedReservationLine[];
};

// ---- 出力: イベント ----
export type ReservationLine = { readonly productCode: StockProductCode; readonly quantity: StockQuantity };

export type ReserveStockEvent =
  | { readonly kind: "StockReserved"; readonly order: OrderReference; readonly lines: readonly ReservationLine[] }
  | {
      readonly kind: "StockReservationFailed";
      readonly order: OrderReference;
      readonly shortProducts: readonly StockProductCode[];
    };

// ---- 依存（読み込み） ----
export type GetAvailableStock = (productCode: StockProductCode) => StockQuantity;

// ---- ワークフロー本体 ----
// 在庫の減算は、ワークフローの外（infrastructure）でイベントを受けて、同じトランザクションで行う
export type ReserveStockWorkflow = (command: ReserveStockCommand) => Result<ReserveStockEvent, ValidationError>;
