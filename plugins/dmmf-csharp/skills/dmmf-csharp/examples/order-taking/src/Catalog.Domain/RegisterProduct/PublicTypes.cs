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

// 保存の答え: 追加した OR 製品コードがすでに登録されていた（何も変えていない）
public sealed record ProductAdded;
public sealed record ProductCodeTaken;
public union SaveProductResult(ProductAdded, ProductCodeTaken);

/// <summary>
/// 製品を保存する。製品コードがまだ登録されていないときだけ追加し、登録済みなら何も変えずに ProductCodeTaken を返す（上書きしない）。
/// 確認と追加は、保存先が1回の操作で行う（DB では製品コードを主キー（一意制約）にする）。
/// ProductCodeExists の確認の後に、同時に進んだ登録が同じ製品コードを先に保存した場合も、これで上書きを防ぐ。
/// </summary>
public delegate Task<SaveProductResult> SaveProduct(Product product);

// ---- ワークフロー本体 ----
// 読み込み（重複の確認）→ 判断 → 保存 までをワークフローが行う（ルール7）
public delegate Task<Result<ProductRegistered, RegisterProductError>> RegisterProductWorkflow(RegisterProductCommand command);
