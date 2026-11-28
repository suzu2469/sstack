import { err, mapError, ok, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Actor, Product } from "../common/catalog-types";
import { ProductAccessPolicy } from "../common/product-access-policy";
import { CatalogProductCode, ProductName, UnitPrice } from "../common/simple-types";
import type {
  ProductCodeExists,
  RegisterProductDependencies,
  RegisterProductError,
  RegisterProductWorkflow,
  UnvalidatedProduct,
} from "./public-types";

// Authorize → Validate → EnsureUnique → Save → ProductRegistered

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

export const registerProduct =
  (deps: RegisterProductDependencies): RegisterProductWorkflow =>
  async (command) => {
    const authorized = authorize(command.actor);
    if (!authorized.ok) return authorized;
    const product = mapError((error: ValidationError): RegisterProductError => ({ kind: "Validation", error }))(
      validateProduct(command.product),
    );
    if (!product.ok) return product;
    const unique = ensureUnique(deps.productCodeExists, product.value);
    if (!unique.ok) return unique;

    await deps.saveProduct(unique.value);
    return ok({ kind: "ProductRegistered", product: unique.value });
  };
