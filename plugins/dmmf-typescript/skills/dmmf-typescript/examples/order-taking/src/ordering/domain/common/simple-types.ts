import type { Brand } from "../../../lib/brand";
import { err, map, ok, type Result } from "../../../lib/result";

// ルール1: プリミティブを裸で使わず、制約付きの型で包む。
// - 型はブランド型にする（Brand<string, "OrderId"> など）。ただの string を渡すとコンパイルエラーになる
// - 型と同じ名前の定数（コンパニオン）に create（Result を返す）と value を置く
// - ブランド型へのキャスト（as）は、このファイル（simple-types.ts）の create の中だけで行う

export type ValidationError = { readonly fieldName: string; readonly message: string };

/** 制約付きの型を作るための共通ヘルパー。ctor にはブランド型へのキャストを渡す */
const ConstrainedType = {
  fail: (fieldName: string, message: string): Result<never, ValidationError> =>
    err({ fieldName, message }),

  createString: <T>(
    fieldName: string,
    ctor: (value: string) => T,
    maxLength: number,
    input: string,
  ): Result<T, ValidationError> => {
    if (input.trim() === "") return ConstrainedType.fail(fieldName, "必須です");
    if (input.length > maxLength)
      return ConstrainedType.fail(fieldName, `${maxLength}文字以内で入力してください`);
    return ok(ctor(input));
  },

  createLike: <T>(
    fieldName: string,
    ctor: (value: string) => T,
    pattern: RegExp,
    input: string,
  ): Result<T, ValidationError> => {
    if (input.trim() === "") return ConstrainedType.fail(fieldName, "必須です");
    if (!pattern.test(input))
      return ConstrainedType.fail(fieldName, `形式が正しくありません: '${input}'`);
    return ok(ctor(input));
  },

  createInt: <T>(
    fieldName: string,
    ctor: (value: number) => T,
    minValue: number,
    maxValue: number,
    input: number,
  ): Result<T, ValidationError> => {
    if (!Number.isInteger(input)) return ConstrainedType.fail(fieldName, "整数で入力してください");
    if (input < minValue || input > maxValue)
      return ConstrainedType.fail(fieldName, `${minValue}〜${maxValue}の範囲で入力してください`);
    return ok(ctor(input));
  },

  createNumber: <T>(
    fieldName: string,
    ctor: (value: number) => T,
    minValue: number,
    maxValue: number,
    input: number,
  ): Result<T, ValidationError> => {
    if (!Number.isFinite(input) || input < minValue || input > maxValue)
      return ConstrainedType.fail(fieldName, `${minValue}〜${maxValue}の範囲で入力してください`);
    return ok(ctor(input));
  },
} as const;

/** 最大50文字の空でない文字列 */
export type String50 = Brand<string, "String50">;

export const String50 = {
  value: (s: String50): string => s,
  create: (fieldName: string, input: string): Result<String50, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as String50, 50, input),
  /** 空なら undefined（値なし）として成功させる */
  createOptional: (fieldName: string, input: string): Result<String50 | undefined, ValidationError> =>
    input.trim() === "" ? ok(undefined) : String50.create(fieldName, input),
} as const;

export type EmailAddress = Brand<string, "EmailAddress">;

export const EmailAddress = {
  value: (s: EmailAddress): string => s,
  create: (fieldName: string, input: string): Result<EmailAddress, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as EmailAddress, /^[^@\s]+@[^@\s]+$/, input),
} as const;

/** 郵便番号（123-4567 または 1234567） */
export type ZipCode = Brand<string, "ZipCode">;

export const ZipCode = {
  value: (s: ZipCode): string => s,
  create: (fieldName: string, input: string): Result<ZipCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as ZipCode, /^\d{3}-?\d{4}$/, input),
} as const;

export type OrderId = Brand<string, "OrderId">;

export const OrderId = {
  value: (s: OrderId): string => s,
  create: (fieldName: string, input: string): Result<OrderId, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as OrderId, 50, input),
} as const;

export type OrderLineId = Brand<string, "OrderLineId">;

export const OrderLineId = {
  value: (s: OrderLineId): string => s,
  create: (fieldName: string, input: string): Result<OrderLineId, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as OrderLineId, 50, input),
} as const;

/** ウィジェットの製品コード: "W" + 数字4桁 */
export type WidgetCode = Brand<string, "WidgetCode">;

export const WidgetCode = {
  value: (s: WidgetCode): string => s,
  create: (fieldName: string, input: string): Result<WidgetCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as WidgetCode, /^W\d{4}$/, input),
} as const;

/** ギズモの製品コード: "G" + 数字3桁 */
export type GizmoCode = Brand<string, "GizmoCode">;

export const GizmoCode = {
  value: (s: GizmoCode): string => s,
  create: (fieldName: string, input: string): Result<GizmoCode, ValidationError> =>
    ConstrainedType.createLike(fieldName, (s) => s as GizmoCode, /^G\d{3}$/, input),
} as const;

// ルール2: 「AまたはB」は判別共用体（kind で区別するユニオン型）で表す
export type ProductCode =
  | { readonly kind: "Widget"; readonly code: WidgetCode }
  | { readonly kind: "Gizmo"; readonly code: GizmoCode };

export const ProductCode = {
  // switch に default を書かず、ケースを列挙する（ケースを足したときにコンパイラと lint が漏れを教えてくれる）
  value: (productCode: ProductCode): string => {
    switch (productCode.kind) {
      case "Widget":
        return WidgetCode.value(productCode.code);
      case "Gizmo":
        return GizmoCode.value(productCode.code);
    }
  },
  create: (fieldName: string, code: string): Result<ProductCode, ValidationError> => {
    if (code.trim() === "") return ConstrainedType.fail(fieldName, "必須です");
    if (code.startsWith("W"))
      return map((c: WidgetCode): ProductCode => ({ kind: "Widget", code: c }))(
        WidgetCode.create(fieldName, code),
      );
    if (code.startsWith("G"))
      return map((c: GizmoCode): ProductCode => ({ kind: "Gizmo", code: c }))(
        GizmoCode.create(fieldName, code),
      );
    return ConstrainedType.fail(fieldName, `不明な製品コードです: '${code}'`);
  },
} as const;

/** 個数（1〜1000の整数） */
export type UnitQuantity = Brand<number, "UnitQuantity">;

export const UnitQuantity = {
  value: (q: UnitQuantity): number => q,
  create: (fieldName: string, input: number): Result<UnitQuantity, ValidationError> =>
    ConstrainedType.createInt(fieldName, (n) => n as UnitQuantity, 1, 1000, input),
} as const;

/** 重さ（0.05〜100kg） */
export type KilogramQuantity = Brand<number, "KilogramQuantity">;

export const KilogramQuantity = {
  value: (q: KilogramQuantity): number => q,
  create: (fieldName: string, input: number): Result<KilogramQuantity, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as KilogramQuantity, 0.05, 100, input),
} as const;

// ルール3: 「ウィジェットは個数、ギズモは重さ」という業務ルールを型で表す
export type OrderQuantity =
  | { readonly kind: "Units"; readonly quantity: UnitQuantity }
  | { readonly kind: "Kilograms"; readonly quantity: KilogramQuantity };

export const OrderQuantity = {
  value: (quantity: OrderQuantity): number => {
    switch (quantity.kind) {
      case "Units":
        return UnitQuantity.value(quantity.quantity);
      case "Kilograms":
        return KilogramQuantity.value(quantity.quantity);
    }
  },
  create: (
    fieldName: string,
    productCode: ProductCode,
    quantity: number,
  ): Result<OrderQuantity, ValidationError> => {
    switch (productCode.kind) {
      case "Widget":
        return map((q: UnitQuantity): OrderQuantity => ({ kind: "Units", quantity: q }))(
          UnitQuantity.create(fieldName, quantity),
        );
      case "Gizmo":
        return map((q: KilogramQuantity): OrderQuantity => ({ kind: "Kilograms", quantity: q }))(
          KilogramQuantity.create(fieldName, quantity),
        );
    }
  },
} as const;

/**
 * 単価・明細金額（0〜1000）。
 * 注意: number は2進の浮動小数点数なので、本番の金額は整数の最小単位（円、セント）で持つか、
 * decimal のライブラリを使う。お手本では本と同じ値を使うために number のままにしている。
 */
export type Price = Brand<number, "Price">;

export const Price = {
  value: (p: Price): number => p,
  create: (fieldName: string, input: number): Result<Price, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as Price, 0, 1000, input),
  multiply: (quantity: number, price: Price): Result<Price, ValidationError> =>
    Price.create("LinePrice", Price.value(price) * quantity),
} as const;

/** 請求額（0〜10000） */
export type BillingAmount = Brand<number, "BillingAmount">;

export const BillingAmount = {
  value: (a: BillingAmount): number => a,
  create: (fieldName: string, input: number): Result<BillingAmount, ValidationError> =>
    ConstrainedType.createNumber(fieldName, (n) => n as BillingAmount, 0, 10000, input),
  sumPrices: (prices: readonly Price[]): Result<BillingAmount, ValidationError> =>
    BillingAmount.create(
      "AmountToBill",
      prices.reduce((total, price) => total + Price.value(price), 0),
    ),
} as const;
