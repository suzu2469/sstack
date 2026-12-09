import { err, mapError, ok, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Actor, Product } from "../common/catalog-types";
import { ProductAccessPolicy } from "../common/product-access-policy";
import { CatalogProductCode, ProductName, UnitPrice } from "../common/simple-types";
import type {
  ProductCodeExists,
  ProductRegistered,
  RegisterProductDependencies,
  RegisterProductError,
  RegisterProductWorkflow,
  SaveProductResult,
  UnvalidatedProduct,
} from "./public-types";

// Authorize → Validate → EnsureUnique → Save（まだ登録されていないときだけ追加）→ ProductRegistered

// 権限の確認は業務ルールなので、ワークフローの最初のステップにする
const authorize = (actor: Actor): Result<Actor, RegisterProductError> =>
  ProductAccessPolicy.canManageProducts(actor)
    ? ok(actor)
    : err({ kind: "NotAuthorized", reason: "製品を登録できるのはカタログ管理者だけです" });

const validateProduct = (input: UnvalidatedProduct): Result<Product, ValidationError> => {
  const code = CatalogProductCode.create("ProductCode", input.productCode);
  if (!code.ok) return code;
  const name = ProductName.create("Name", input.name);
  if (!name.ok) return name;
  const unitPrice = UnitPrice.create("UnitPrice", input.unitPrice);
  if (!unitPrice.ok) return unitPrice;

  return ok({
    code: code.value,
    name: name.value,
    unitPrice: unitPrice.value,
    visibility: input.publish ? "Published" : "Hidden",
  });
};

const ensureUnique = (productCodeExists: ProductCodeExists, product: Product): Result<Product, RegisterProductError> =>
  productCodeExists(product.code) ? err({ kind: "DuplicateProductCode", productCode: product.code }) : ok(product);

// 保存の結果 → 登録した OR 登録済みの製品コード。保存のときに登録済みなら（ステップ3の後に、同時に進んだ登録が
// 先に保存した）、ステップ3と同じ「登録済みの製品コード」で終わる（何も保存しておらず、イベントも出さない）
const toRegistration = (product: Product, saved: SaveProductResult): Result<ProductRegistered, RegisterProductError> => {
  switch (saved) {
    case "Added":
      return ok({ kind: "ProductRegistered", product });
    case "AlreadyRegistered":
      return err({ kind: "DuplicateProductCode", productCode: product.code });
  }
};

export const registerProduct =
  (deps: RegisterProductDependencies): RegisterProductWorkflow =>
  async (command) => {
    const authorized = authorize(command.actor);
    if (!authorized.ok) return authorized;
    const product = mapError((error: ValidationError): RegisterProductError => ({ kind: "Validation", error }))(
      validateProduct(command.product),
    );
    if (!product.ok) return product;
    // ふつうの重複は、保存の前にここで分かる
    const unique = ensureUnique(deps.productCodeExists, product.value);
    if (!unique.ok) return unique;

    // 製品コードがまだ登録されていないときだけ追加する（同時に進んだ登録への最後の守り）
    return toRegistration(unique.value, await deps.saveProduct(unique.value));
  };
