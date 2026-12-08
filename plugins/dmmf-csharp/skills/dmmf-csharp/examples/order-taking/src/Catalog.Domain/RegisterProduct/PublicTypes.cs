// 流れは docs/workflows/register-product.md（ワークフローの文書）、守る性質は docs/workflows/register-product.qnt（形式仕様）。型より先にそちらを読む。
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

/// <summary>登録した製品を保存する</summary>
public delegate Task SaveProduct(Product product);

// ---- ワークフロー本体 ----
// 読み込み（重複の確認）→ 判断 → 保存 までをワークフローが行う（ルール7）
public delegate Task<Result<ProductRegistered, RegisterProductError>> RegisterProductWorkflow(RegisterProductCommand command);
