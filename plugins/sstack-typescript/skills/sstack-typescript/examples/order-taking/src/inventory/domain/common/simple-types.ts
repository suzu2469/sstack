import type { Brand } from "../../../lib/brand";
import { ok, type Result } from "../../../lib/result";
import { ConstrainedType, type ValidationError } from "../../../shared-kernel/validation";

// 在庫コンテキストの型。注文やカタログの製品コードとは別物（ルール12: 意図的な重複）。
// ブランド型へのキャスト（as）は、このファイルの中だけで行う（ルール1）。
// 数量はどれも製品の単位の数（ウィジェットは個数、ギズモは kg）。

/** 在庫の製品コード */
export type StockProductCode = Brand<string, "StockProductCode">;

export const StockProductCode = {
  value: (s: StockProductCode): string => s,
  create: (fieldName: string, input: string): Result<StockProductCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as StockProductCode, /^(W\d{4}|G\d{3})$/, input),
} as const;

/** 在庫の数量（0〜1000000。在庫数に使う） */
export type StockQuantity = Brand<number, "StockQuantity">;

export const StockQuantity = {
  value: (q: StockQuantity): number => q,
  create: (fieldName: string, input: number): Result<StockQuantity, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as StockQuantity, 0, 1_000_000, input),
  zero: 0 as StockQuantity,
  /** 在庫（available）が、必要な数量（required）に足りないか */
  isShortOf: (required: RequiredQuantity, available: StockQuantity): boolean => available < required,
  /** 引き当てた後の在庫。足りることを isShortOf で確かめてから呼ぶ（足りなければ 0） */
  remainingAfter: (available: StockQuantity, required: RequiredQuantity): StockQuantity =>
    Math.max(available - required, 0) as StockQuantity,
} as const;

/** 引き当てる数量（0 より大きく 1000000 以下。0 は受け付けない。ギズモの 0.05 kg なども受け付ける） */
export type ReservationQuantity = Brand<number, "ReservationQuantity">;

export const ReservationQuantity = {
  value: (q: ReservationQuantity): number => q,
  create: (fieldName: string, input: number): Result<ReservationQuantity, ValidationError> =>
    Number.isFinite(input) && input > 0 && input <= 1_000_000
      ? ok(input as ReservationQuantity)
      : ConstrainedType.fail(fieldName, "0より大きく1000000以下の数を入力してください"),
} as const;

/**
 * 製品ごとに合計した、引き当てに必要な数量（同じ製品の明細の、引き当てる数量の合計。0 より大きい）。
 * 合計なので 1000000 を超えることがある（そのときは在庫が必ず足りない）。
 */
export type RequiredQuantity = Brand<number, "RequiredQuantity">;

export const RequiredQuantity = {
  value: (q: RequiredQuantity): number => q,
  /** 1つの明細の数量 */
  of: (quantity: ReservationQuantity): RequiredQuantity => ReservationQuantity.value(quantity) as RequiredQuantity,
  /** 同じ製品の明細の数量を足す */
  add: (required: RequiredQuantity, quantity: ReservationQuantity): RequiredQuantity =>
    (required + quantity) as RequiredQuantity,
} as const;

/** 引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの） */
export type OrderReference = Brand<string, "OrderReference">;

export const OrderReference = {
  value: (s: OrderReference): string => s,
  create: (fieldName: string, input: string): Result<OrderReference, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as OrderReference, 50, input),
} as const;
