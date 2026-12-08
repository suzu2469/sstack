// 流れは docs/workflows/reserve-stock.md（ワークフローの文書）、守る性質は docs/workflows/reserve-stock.qnt（形式仕様）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { OrderReference, StockProductCode, StockQuantity } from "../common/simple-types";

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// 読み込み（今の在庫）→ 判断（引き当てるか）→ 保存（引き当て後の在庫とイベント）までをワークフローが行う（ルール7）。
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

/** ある製品の在庫数 */
export type StockLevel = { readonly productCode: StockProductCode; readonly quantity: StockQuantity };

// ---- 依存（I/O） ----

/** 製品の今の在庫数を読み込む */
export type GetAvailableStock = (productCode: StockProductCode) => Promise<StockQuantity>;

/**
 * 引き当て後の在庫数と、他のコンテキストに知らせるイベントを、まとめて保存する。
 * 引き当てなかったとき（在庫が足りなかったとき）は、在庫数は空でイベントだけを保存する。
 * 全部保存されるか、何も保存されないかのどちらか（infrastructure がトランザクションとアウトボックスで実装する）。
 */
export type SaveStockReservation = (stock: readonly StockLevel[], event: ReserveStockEvent) => Promise<void>;

export type ReserveStockDependencies = {
  readonly getAvailableStock: GetAvailableStock;
  readonly saveStockReservation: SaveStockReservation;
};

// ---- ワークフロー本体 ----
export type ReserveStockWorkflow = (command: ReserveStockCommand) => Promise<Result<ReserveStockEvent, ValidationError>>;
