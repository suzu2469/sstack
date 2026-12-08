// 流れは docs/workflows/reserve-stock.md（ワークフローの文書）、守る性質は docs/workflows/reserve-stock.qnt（形式仕様）。型より先にそちらを読む。
import type { NonEmptyArray } from "../../../lib/non-empty-array";
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { OrderReference, ReservationQuantity, StockProductCode, StockQuantity } from "../common/simple-types";

// =====================================================================
// 「在庫を引き当てる」ワークフロー（コマンド）
// 注文コンテキストの OrderPlaced イベントを受けて動く（ルール15: ドメインをまたぐ更新はイベントで）。
// 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す。
// 読み込み（今の在庫）→ 判断（引き当てるか）→ 保存（引き当て後の在庫とイベント）までをワークフローが行う（ルール7）。
// =====================================================================

// ---- 入力 ----
// 外から来たままの値（腐敗防止層で変換した OrderPlaced）。明細が空のことも、数量が0のこともありうる（検証で検証エラーにする）
export type UnvalidatedReservationLine = { readonly productCode: string; readonly quantity: number };

export type ReserveStockCommand = {
  readonly orderId: string;
  readonly lines: readonly UnvalidatedReservationLine[];
};

// ---- 出力: イベント ----
/** 引き当ての明細 = 在庫の製品コード AND 引き当てる数量（0 より大きい） */
export type ReservationLine = { readonly productCode: StockProductCode; readonly quantity: ReservationQuantity };

export type ReserveStockEvent =
  /** 引き当てた。明細は1つ以上 */
  | { readonly kind: "StockReserved"; readonly order: OrderReference; readonly lines: NonEmptyArray<ReservationLine> }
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
