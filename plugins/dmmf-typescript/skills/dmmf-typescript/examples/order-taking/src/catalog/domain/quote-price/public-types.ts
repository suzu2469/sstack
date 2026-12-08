// 流れは docs/workflows/quote-price.md（ワークフローの文書）、守る性質は docs/workflows/quote-price.qnt（形式仕様）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Actor, Product } from "../common/catalog-types";
import type { CatalogProductCode, Money, ProductName, QuoteQuantity } from "../common/simple-types";

// =====================================================================
// 「見積もる」ワークフロー（クエリ）
// 状態を変えないクエリだが、入力の検証、見てよい製品かの判定、割引の計算というルールがあり、
// 失敗のしかたも複数あるので、ワークフローにしている（ルール11: クエリでもワークフローにしてよい）。
// =====================================================================

// ---- 入力 ----
export type UnvalidatedQuoteLine = { readonly productCode: string; readonly quantity: number };

export type QuotePriceQuery = { readonly actor: Actor; readonly lines: readonly UnvalidatedQuoteLine[] };

// ---- 出力（イベントではなく、読み取りの結果） ----
export type QuoteLine = {
  readonly productCode: CatalogProductCode;
  readonly name: ProductName;
  readonly quantity: QuoteQuantity;
  readonly lineTotal: Money;
};

export type PriceQuote = {
  readonly lines: readonly QuoteLine[];
  readonly subtotal: Money;
  readonly discount: Money;
  readonly total: Money;
};

// ---- エラー ----
export type QuotePriceError =
  | { readonly kind: "Validation"; readonly error: ValidationError }
  | { readonly kind: "ProductNotFound"; readonly productCode: string };

// ---- 依存（I/O） ----
export type FindProduct = (productCode: CatalogProductCode) => Product | undefined;

// ---- ワークフロー本体 ----
export type QuotePriceWorkflow = (query: QuotePriceQuery) => Result<PriceQuote, QuotePriceError>;
