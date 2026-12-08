// 流れは docs/workflows/register-product.md（ワークフローの文書）、守る性質は docs/workflows/register-product.qnt（形式仕様）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Actor, Product } from "../common/catalog-types";
import type { CatalogProductCode } from "../common/simple-types";

// =====================================================================
// 「製品を登録する」ワークフロー（コマンド）
// 以前は「入力を検証して保存するだけの CRUD」だったが、実際には
// 権限の確認・重複の確認・登録したことを他に知らせるイベントがあるので、ワークフローにした（ルール11）。
// =====================================================================

// ---- 入力 ----
export type UnvalidatedProduct = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
  readonly publish: boolean;
};

/** コマンドには「誰が操作したか」を含める。権限の判定はワークフローの中で行う */
export type RegisterProductCommand = { readonly actor: Actor; readonly product: UnvalidatedProduct };

// ---- 出力: イベント ----
export type ProductRegistered = { readonly kind: "ProductRegistered"; readonly product: Product };

// ---- エラー ----
export type RegisterProductError =
  | { readonly kind: "NotAuthorized"; readonly reason: string }
  | { readonly kind: "Validation"; readonly error: ValidationError }
  | { readonly kind: "DuplicateProductCode"; readonly productCode: CatalogProductCode };

// ---- 依存（I/O） ----
export type ProductCodeExists = (productCode: CatalogProductCode) => boolean;

/**
 * 製品を保存した結果: 追加した（Added）OR その製品コードはもう登録されていた（AlreadyRegistered。
 * ステップ3の確認の後で、同時に進んだ別の登録が先に保存した）
 */
export type SaveProductResult = "Added" | "AlreadyRegistered";

/**
 * 製品コードがまだ登録されていないときだけ、製品を追加する（登録済みの製品は上書きしない）。
 * 確かめることと追加することを1回の操作で行う（infrastructure が DB の主キー・一意制約で実装する）。
 */
export type SaveProduct = (product: Product) => Promise<SaveProductResult>;

export type RegisterProductDependencies = {
  readonly productCodeExists: ProductCodeExists;
  readonly saveProduct: SaveProduct;
};

// ---- ワークフロー本体 ----
// 読み込み（重複の確認）→ 判断 → 保存 までをワークフローが行う（ルール7）
export type RegisterProductWorkflow = (
  command: RegisterProductCommand,
) => Promise<Result<ProductRegistered, RegisterProductError>>;
