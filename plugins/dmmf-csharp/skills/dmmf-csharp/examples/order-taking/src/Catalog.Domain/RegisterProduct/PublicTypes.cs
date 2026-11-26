using Catalog.Domain.Common;
using SharedKernel;

namespace Catalog.Domain.RegisterProduct;

// =====================================================================
// 「製品を登録する」ワークフロー（コマンド）
// 以前は「入力を検証して保存するだけの CRUD」だったが、実際には
// 権限の確認・重複の確認・登録したことを他に知らせるイベントがあるので、ワークフローにした（ルール11）。
// =====================================================================

// ---- 入力 ----
public sealed record UnvalidatedProduct(string? ProductCode, string? Name, decimal UnitPrice, bool Publish);

/// <summary>コマンドには「誰が操作したか」を含める。権限の判定はワークフローの中で行う</summary>
public sealed record RegisterProductCommand(Actor Actor, UnvalidatedProduct Product);

// ---- 出力: イベント ----
public sealed record ProductRegistered(Product Product);

// ---- エラー ----
public sealed record NotAuthorized(string Reason);
public sealed record DuplicateProductCode(string ProductCode);
public union RegisterProductError(NotAuthorized, ValidationError, DuplicateProductCode);

// ---- 依存（I/O） ----
public delegate bool ProductCodeExists(CatalogProductCode productCode);

// ---- ワークフロー本体 ----
// 保存はワークフローの外（Infrastructure）でイベントを受けて行う（読み込み → 純粋な処理 → 書き込み）
public delegate Result<ProductRegistered, RegisterProductError> RegisterProductWorkflow(RegisterProductCommand command);
