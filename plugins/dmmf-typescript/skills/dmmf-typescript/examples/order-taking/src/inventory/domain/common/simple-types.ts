import type { Brand } from "../../../lib/brand";
import type { Result } from "../../../lib/result";
import { ConstrainedType, type ValidationError } from "../../../shared-kernel/validation";

// 在庫コンテキストの型。注文やカタログの製品コードとは別物（ルール12: 意図的な重複）。
// ブランド型へのキャスト（as）は、このファイルの中だけで行う（ルール1）。

/** 在庫の製品コード */
export type StockProductCode = Brand<string, "StockProductCode">;

export const StockProductCode = {
  value: (s: StockProductCode): string => s,
  create: (fieldName: string, input: string): Result<StockProductCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as StockProductCode, /^(W\d{4}|G\d{3})$/, input),
} as const;

/** 在庫の数量（0以上。個数でも重さでもよい） */
export type StockQuantity = Brand<number, "StockQuantity">;

export const StockQuantity = {
  value: (q: StockQuantity): number => q,
  create: (fieldName: string, input: number): Result<StockQuantity, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as StockQuantity, 0, 1_000_000, input),
  zero: 0 as StockQuantity,
  sum: (quantities: readonly StockQuantity[]): StockQuantity =>
    quantities.reduce((total, q) => total + q, 0) as StockQuantity,
  /** 在庫（available）が、必要な数量（required）に足りないか */
  isShortOf: (required: StockQuantity, available: StockQuantity): boolean => available < required,
  /** 引き当てた後の在庫。足りることを isShortOf で確かめてから呼ぶ（足りなければ 0） */
  remainingAfter: (available: StockQuantity, reserved: StockQuantity): StockQuantity =>
    Math.max(available - reserved, 0) as StockQuantity,
} as const;

/** 引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの） */
export type OrderReference = Brand<string, "OrderReference">;

export const OrderReference = {
  value: (s: OrderReference): string => s,
  create: (fieldName: string, input: string): Result<OrderReference, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as OrderReference, 50, input),
} as const;
