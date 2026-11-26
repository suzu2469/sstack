namespace SharedKernel

open System
open System.Text.RegularExpressions

// 共有カーネル（ルール13）: 複数のコンテキストで意味が完全に同じ、小さな型だけを置く。
// 検証エラーと、制約付きの型を作るための共通ヘルパー。注文とカタログの両方で使うようになったので、ここに移した。
// Result とその合成は FsToolkit.ErrorHandling を使う。

type ValidationError = { FieldName: string; Message: string }

/// 制約付きの型を作るための共通ヘルパー
module ConstrainedType =

    let private fail fieldName message =
        Error { FieldName = fieldName; Message = message }

    let createString fieldName ctor maxLength (input: string) =
        if String.IsNullOrWhiteSpace input then fail fieldName "必須です"
        elif input.Length > maxLength then fail fieldName $"{maxLength}文字以内で入力してください"
        else Ok(ctor input)

    let createLike fieldName ctor (pattern: string) (input: string) =
        if String.IsNullOrWhiteSpace input then fail fieldName "必須です"
        elif not (Regex.IsMatch(input, pattern)) then fail fieldName $"形式が正しくありません: '{input}'"
        else Ok(ctor input)

    let createInt fieldName ctor (minValue: int) (maxValue: int) (input: decimal) =
        if input <> Decimal.Truncate input then fail fieldName "整数で入力してください"
        elif input < decimal minValue || input > decimal maxValue then
            fail fieldName $"{minValue}〜{maxValue}の範囲で入力してください"
        else Ok(ctor (int input))

    let createDecimal fieldName ctor (minValue: decimal) (maxValue: decimal) (input: decimal) =
        if input < minValue || input > maxValue then
            fail fieldName $"{minValue}〜{maxValue}の範囲で入力してください"
        else Ok(ctor input)
