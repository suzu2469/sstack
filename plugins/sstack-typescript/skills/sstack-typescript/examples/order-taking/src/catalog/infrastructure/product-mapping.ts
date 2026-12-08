import type { ProductRegisteredDto, ProductSummary } from "../contracts";
import type { Product, ProductVisibility } from "../domain/common/catalog-types";
import { ProductAccessPolicy } from "../domain/common/product-access-policy";
import { CatalogProductCode, ProductName, UnitPrice } from "../domain/common/simple-types";
import type { ProductRegistered } from "../domain/register-product";
import type { Result } from "../../lib/result";
import type { ValidationError } from "../../shared-kernel/validation";
import type { ProductRecord } from "./product-store";

// 保存形式・公開契約とドメイン型の変換（ルール8）

export const toVisibility = (record: ProductRecord): ProductVisibility => (record.isPublished ? "Published" : "Hidden");

// 保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー（例外でよい）
const orFail = <T>(result: Result<T, ValidationError>): T => {
  if (!result.ok) throw new Error(`保存済みの製品データが不正です: ${result.error.message}`);
  return result.value;
};

export const toDomain = (record: ProductRecord): Product => ({
  code: orFail(CatalogProductCode.create("ProductCode", record.productCode)),
  name: orFail(ProductName.create("Name", record.name)),
  unitPrice: orFail(UnitPrice.create("UnitPrice", record.unitPrice)),
  visibility: toVisibility(record),
});

export const toRecord = (product: Product): ProductRecord => ({
  productCode: CatalogProductCode.value(product.code),
  name: ProductName.value(product.name),
  unitPrice: UnitPrice.value(product.unitPrice),
  isPublished: ProductAccessPolicy.isOrderable(product.visibility),
});

export const toSummary = (product: Product): ProductSummary => ({
  productCode: CatalogProductCode.value(product.code),
  name: ProductName.value(product.name),
  unitPrice: UnitPrice.value(product.unitPrice),
});

export const toContract = (registered: ProductRegistered): ProductRegisteredDto => toRecord(registered.product);
