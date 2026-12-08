// 流れは docs/workflows/quote-price.md（ワークフローの文書）、守る性質は docs/workflows/quote-price.qnt（形式仕様）。型より先にそちらを読む。
namespace Catalog.Domain.QuotePrice

open SharedKernel
open Catalog.Domain.Common

// =====================================================================
// 「見積もる」ワークフロー（クエリ）
// 状態を変えないクエリだが、入力の検証、見てよい製品かの判定、割引の計算というルールがあり、
// 失敗のしかたも複数あるので、ワークフローにしている（ルール11: クエリでもワークフローにしてよい）。
// =====================================================================

// ---- 入力 ----
type UnvalidatedQuoteLine =
    { ProductCode: string
      Quantity: decimal }

type QuotePriceQuery =
    { Actor: Actor
      Lines: UnvalidatedQuoteLine list }

// ---- 出力（イベントではなく、読み取りの結果） ----
type QuoteLine =
    { ProductCode: CatalogProductCode
      Name: ProductName
      Quantity: QuoteQuantity
      LineTotal: Money }

type PriceQuote =
    { Lines: QuoteLine list
      Subtotal: Money
      Discount: Money
      Total: Money }

// ---- エラー ----
[<RequireQualifiedAccess>]
type QuotePriceError =
    | Validation of ValidationError
    | ProductNotFound of productCode: string

// ---- 依存（I/O） ----
type FindProduct = CatalogProductCode -> Product option

// ---- ワークフロー本体 ----
type QuotePriceWorkflow = QuotePriceQuery -> Result<PriceQuote, QuotePriceError>
