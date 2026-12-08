// 流れは docs/workflows/quote-price.md（ワークフローの文書）、守る性質は docs/workflows/quote-price.qnt（形式仕様）。型より先にそちらを読む。
using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.QuotePrice;

// =====================================================================
// 「見積もる」ワークフロー（クエリ）
// 状態を変えないクエリだが、入力の検証、見てよい製品かの判定、割引の計算というルールがあり、
// 失敗のしかたも複数あるので、ワークフローにしている（ルール11: クエリでもワークフローにしてよい）。
// =====================================================================

// ---- 入力 ----
public sealed record UnvalidatedQuoteLine(string? ProductCode, decimal Quantity);

public sealed record QuotePriceQuery(Actor Actor, IReadOnlyList<UnvalidatedQuoteLine> Lines);

// ---- 出力（イベントではなく、読み取りの結果） ----
public sealed record QuoteLine(CatalogProductCode ProductCode, ProductName Name, QuoteQuantity Quantity, Money LineTotal);

public sealed record PriceQuote(IReadOnlyList<QuoteLine> Lines, Money Subtotal, Money Discount, Money Total);

// ---- エラー ----
public sealed record ProductNotFound(string ProductCode);
public union QuotePriceError(ValidationError, ProductNotFound);

// ---- 依存（I/O） ----
public delegate Product? FindProduct(CatalogProductCode productCode);

// ---- ワークフロー本体 ----
public delegate Result<PriceQuote, QuotePriceError> QuotePriceWorkflow(QuotePriceQuery query);
