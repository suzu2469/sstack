// 流れは docs/workflows/register-product.md（ワークフローの文書）、守る性質は docs/workflows/register-product.qnt（形式仕様）。型より先にそちらを読む。
namespace Catalog.Domain.RegisterProduct

open SharedKernel
open Catalog.Domain.Common

// =====================================================================
// 「製品を登録する」ワークフロー（コマンド）
// 以前は「入力を検証して保存するだけの CRUD」だったが、実際には
// 権限の確認・重複の確認・登録したことを他に知らせるイベントがあるので、ワークフローにした（ルール11）。
// =====================================================================

// ---- 入力 ----
type UnvalidatedProduct =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      Publish: bool }

/// コマンドには「誰が操作したか」を含める。権限の判定はワークフローの中で行う
type RegisterProductCommand =
    { Actor: Actor
      Product: UnvalidatedProduct }

// ---- 出力: イベント ----
type ProductRegistered = { Product: Product }

// ---- エラー ----
[<RequireQualifiedAccess>]
type RegisterProductError =
    | NotAuthorized of reason: string
    | Validation of ValidationError
    | DuplicateProductCode of productCode: string

// ---- 依存（I/O） ----
type ProductCodeExists = CatalogProductCode -> bool

/// 登録した製品を保存する
type SaveProduct = Product -> Async<unit>

// ---- ワークフロー本体 ----
// 読み込み（重複の確認）→ 判断 → 保存 までをワークフローが行う（ルール7）
type RegisterProductWorkflow = RegisterProductCommand -> Async<Result<ProductRegistered, RegisterProductError>>
