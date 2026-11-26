import type { Brand } from "../../../lib/brand";
import type { Result } from "../../../lib/result";
import { ConstrainedType, type ValidationError } from "../../../shared-kernel/validation";

// カタログ コンテキストの型。注文コンテキストの ProductCode や Price とは別物（ルール12: 意図的な重複）。
// ブランド型へのキャスト（as）は、このファイルの中だけで行う（ルール1）。

/** カタログの製品コード（"W" + 数字4桁、または "G" + 数字3桁） */
export type CatalogProductCode = Brand<string, "CatalogProductCode">;

export const CatalogProductCode = {
  value: (s: CatalogProductCode): string => s,
  create: (fieldName: string, input: string): Result<CatalogProductCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as CatalogProductCode, /^(W\d{4}|G\d{3})$/, input),
} as const;

/** 製品名（最大100文字） */
export type ProductName = Brand<string, "ProductName">;

export const ProductName = {
  value: (s: ProductName): string => s,
  create: (fieldName: string, input: string): Result<ProductName, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as ProductName, 100, input),
} as const;

/** 単価（0〜1000） */
export type UnitPrice = Brand<number, "UnitPrice">;

export const UnitPrice = {
  value: (p: UnitPrice): number => p,
  create: (fieldName: string, input: number): Result<UnitPrice, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as UnitPrice, 0, 1000, input),
} as const;

/** 見積もりの数量（1〜10000の整数） */
export type QuoteQuantity = Brand<number, "QuoteQuantity">;

export const QuoteQuantity = {
  value: (q: QuoteQuantity): number => q,
  create: (fieldName: string, input: number): Result<QuoteQuantity, ValidationError> =>
    ConstrainedType.createInt(fieldName, (n) => n as QuoteQuantity, 1, 10000, input),
} as const;

/** 金額（0以上）。操作の結果も0以上になるようにしてある */
export type Money = Brand<number, "Money">;

export const Money = {
  value: (m: Money): number => m,
  zero: 0 as Money,
  lineTotal: (unitPrice: UnitPrice, quantity: QuoteQuantity): Money => (unitPrice * quantity) as Money,
  sum: (amounts: readonly Money[]): Money => amounts.reduce((total, m) => total + m, 0) as Money,
  /** この金額の percent %（0〜100 に丸める。小数点以下2桁で四捨五入） */
  percent: (percent: number, amount: Money): Money =>
    (Math.round(amount * Math.min(100, Math.max(0, percent))) / 100) as Money,
  /** 差し引き（0未満にはならない） */
  minus: (other: Money, amount: Money): Money => Math.max(0, amount - other) as Money,
} as const;

/** 利用者 ID */
export type UserId = Brand<string, "UserId">;

export const UserId = {
  value: (s: UserId): string => s,
  create: (fieldName: string, input: string): Result<UserId, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as UserId, 50, input),
} as const;
