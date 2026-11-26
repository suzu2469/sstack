import type { CatalogProductCode, ProductName, UnitPrice, UserId } from "./simple-types";

/** 操作している人。権限や可視性のルールの入力になる */
export type Actor =
  | { readonly kind: "Anonymous" }
  | { readonly kind: "Customer"; readonly userId: UserId }
  | { readonly kind: "CatalogAdmin"; readonly userId: UserId };

/** 製品の公開状態 */
export type ProductVisibility = "Published" | "Hidden";

export type Product = {
  readonly code: CatalogProductCode;
  readonly name: ProductName;
  readonly unitPrice: UnitPrice;
  readonly visibility: ProductVisibility;
};
