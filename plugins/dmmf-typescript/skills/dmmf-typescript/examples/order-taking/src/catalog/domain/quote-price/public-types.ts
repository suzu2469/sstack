// 流れは docs/workflows/quote-price.md（ワークフローの文書）、守る性質は docs/workflows/quote-price.qnt（形式仕様）。型より先にそちらを読む。
import type { NonEmptyArray } from "../../../lib/non-empty-array";
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Product } from "../common/catalog-types";
import type { CatalogProductCode, Money, ProductName, QuoteQuantity } from "../common/simple-types";

// =====================================================================
// 「見積もる」ワークフロー（クエリ）
// 状態を変えないクエリだが、入力の検証、見積もれる（注文できる）製品かの判定、割引の計算というルールがあり、
// 失敗のしかたも複数あるので、ワークフローにしている（ルール11: クエリでもワークフローにしてよい）。
// 見積もりは誰が頼んでも同じになるので、入力に操作する人（Actor）を含めない。非公開の製品は、カタログ管理者が頼んでも
// 「見つからない」になる。
// =====================================================================

// ---- 入力 ----
export type UnvalidatedQuoteLine = { readonly productCode: string; readonly quantity: number };

/** 見積もる明細のリスト（操作する人は含めない） */
export type QuotePriceQuery = { readonly lines: readonly UnvalidatedQuoteLine[] };

// ---- 出力（イベントではなく、読み取りの結果） ----
export type QuoteLine = {
  readonly productCode: CatalogProductCode;
  readonly name: ProductName;
  readonly quantity: QuoteQuantity;
  readonly lineTotal: Money;
};

export type PriceQuote = {
  /** 見積もりの明細は1つ以上 */
  readonly lines: NonEmptyArray<QuoteLine>;
  readonly subtotal: Money;
  /** 割引（小計の5%。0.01 未満は切り捨て）。小計が1000未満なら0 */
  readonly discount: Money;
  readonly total: Money;
};

// ---- エラー ----
export type QuotePriceError =
  | { readonly kind: "Validation"; readonly error: ValidationError }
  /** ない製品と、公開中でない製品は、どちらもこれになる（非公開の製品があることを漏らさない） */
  | { readonly kind: "ProductNotFound"; readonly productCode: string };

// ---- 依存（I/O） ----
/** 製品を読み込む（公開範囲を問わない。見積もれるかはワークフローが判定する） */
export type FindProduct = (productCode: CatalogProductCode) => Product | undefined;

// ---- ワークフロー本体 ----
export type QuotePriceWorkflow = (query: QuotePriceQuery) => Result<PriceQuote, QuotePriceError>;
