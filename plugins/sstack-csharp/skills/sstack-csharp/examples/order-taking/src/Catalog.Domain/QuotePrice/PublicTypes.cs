// 流れは docs/workflows/quote-price.md（ワークフローの文書）、守る性質は docs/workflows/quote-price.qnt（形式仕様）。型より先にそちらを読む。
using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.QuotePrice;

// =====================================================================
// 「見積もる」ワークフロー（クエリ）
// 状態を変えないクエリだが、入力の検証、見積もれる製品（公開中だけ）かの判定、割引の計算というルールがあり、
// 失敗のしかたも複数あるので、ワークフローにしている（ルール11: クエリでもワークフローにしてよい）。
// 見積もりは誰が頼んでも同じなので、入力に操作している人（Actor）を含めない。
// =====================================================================

// ---- 入力 ----
public sealed record UnvalidatedQuoteLine(string? ProductCode, decimal Quantity);

/// <summary>見積もる明細のリストだけ。非公開の製品はカタログ管理者でも見積もれないことが、この型で決まる</summary>
public sealed record QuotePriceQuery(IReadOnlyList<UnvalidatedQuoteLine> Lines);

// ---- 出力（イベントではなく、読み取りの結果） ----
public sealed record QuoteLine(CatalogProductCode ProductCode, ProductName Name, QuoteQuantity Quantity, Money LineTotal);

/// <summary>見積もり。明細は1つ以上（入力の明細と同じ順番）</summary>
public sealed record PriceQuote(NonEmptyList<QuoteLine> Lines, Money Subtotal, Money Discount, Money Total);

// ---- エラー ----
public sealed record ProductNotFound(string ProductCode);
public union QuotePriceError(ValidationError, ProductNotFound);

// ---- 依存（I/O） ----
public delegate Product? FindProduct(CatalogProductCode productCode);

// ---- ワークフロー本体 ----
public delegate Result<PriceQuote, QuotePriceError> QuotePriceWorkflow(QuotePriceQuery query);
