import { err, ok, type Result } from "../lib/result";

// 共有カーネル（ルール13）: 複数のコンテキストで意味が完全に同じ、小さな型だけを置く。
// 検証エラーと、制約付きの型を作るための共通ヘルパー。注文・カタログ・在庫で使うようになったので、ここに移した。
// ブランド型へのキャスト（as）は、各コンテキストの simple-types.ts で ctor として渡す（ここではキャストしない）。
// 変更はすべてのコンテキストに影響するので慎重に扱う。

export type ValidationError = { readonly fieldName: string; readonly message: string };

/** 制約付きの型を作るための共通ヘルパー。ctor にはブランド型へのキャストを渡す */
export const ConstrainedType = {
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
