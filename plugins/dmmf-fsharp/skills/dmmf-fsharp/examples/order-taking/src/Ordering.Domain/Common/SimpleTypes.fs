namespace Ordering.Domain.Common

open System
open System.Text.RegularExpressions

// ルール1: プリミティブを裸で使わず、制約付きの型で包む。
// - 単一ケースの判別共用体にし、ケースを private にする（外からは create でしか作れない）
// - 同じ名前のモジュールに create（Result を返す）と value を置く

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

/// 最大50文字の空でない文字列
type String50 = private String50 of string

module String50 =
    let value (String50 s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName String50 50 input

    /// 空なら None（値なし）として成功させる
    let createOption fieldName input =
        if String.IsNullOrWhiteSpace input then Ok None
        else create fieldName input |> Result.map Some

type EmailAddress = private EmailAddress of string

module EmailAddress =
    let value (EmailAddress s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName EmailAddress @"^[^@\s]+@[^@\s]+$" input

/// 郵便番号（123-4567 または 1234567）
type ZipCode = private ZipCode of string

module ZipCode =
    let value (ZipCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName ZipCode @"^\d{3}-?\d{4}$" input

type OrderId = private OrderId of string

module OrderId =
    let value (OrderId s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName OrderId 50 input

type OrderLineId = private OrderLineId of string

module OrderLineId =
    let value (OrderLineId s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName OrderLineId 50 input

/// ウィジェットの製品コード: "W" + 数字4桁
type WidgetCode = private WidgetCode of string

module WidgetCode =
    let value (WidgetCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName WidgetCode @"^W\d{4}$" input

/// ギズモの製品コード: "G" + 数字3桁
type GizmoCode = private GizmoCode of string

module GizmoCode =
    let value (GizmoCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName GizmoCode @"^G\d{3}$" input

// ルール2: 「AまたはB」は判別共用体で表す
type ProductCode =
    | Widget of WidgetCode
    | Gizmo of GizmoCode

module ProductCode =
    let value productCode =
        match productCode with
        | Widget code -> WidgetCode.value code
        | Gizmo code -> GizmoCode.value code

    let create fieldName (code: string) =
        if String.IsNullOrWhiteSpace code then
            Error { FieldName = fieldName; Message = "必須です" }
        elif code.StartsWith("W") then
            WidgetCode.create fieldName code |> Result.map Widget
        elif code.StartsWith("G") then
            GizmoCode.create fieldName code |> Result.map Gizmo
        else
            Error { FieldName = fieldName; Message = $"不明な製品コードです: '{code}'" }

/// 個数（1〜1000の整数）
type UnitQuantity = private UnitQuantity of int

module UnitQuantity =
    let value (UnitQuantity v) = v

    let create fieldName input =
        ConstrainedType.createInt fieldName UnitQuantity 1 1000 input

/// 重さ（0.05〜100kg）
type KilogramQuantity = private KilogramQuantity of decimal

module KilogramQuantity =
    let value (KilogramQuantity v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName KilogramQuantity 0.05m 100m input

// ルール3: 「ウィジェットは個数、ギズモは重さ」という業務ルールを型で表す
type OrderQuantity =
    | Units of UnitQuantity
    | Kilograms of KilogramQuantity

module OrderQuantity =
    let value quantity =
        match quantity with
        | Units u -> UnitQuantity.value u |> decimal
        | Kilograms k -> KilogramQuantity.value k

    let create fieldName productCode quantity =
        match productCode with
        | Widget _ -> UnitQuantity.create fieldName quantity |> Result.map Units
        | Gizmo _ -> KilogramQuantity.create fieldName quantity |> Result.map Kilograms

/// 単価・明細金額（0〜1000）
type Price = private Price of decimal

module Price =
    let value (Price v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName Price 0m 1000m input

    let multiply quantity price =
        create "LinePrice" (value price * quantity)

/// 請求額（0〜10000）
type BillingAmount = private BillingAmount of decimal

module BillingAmount =
    let value (BillingAmount v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName BillingAmount 0m 10000m input

    let sumPrices prices =
        prices |> List.sumBy Price.value |> create "AmountToBill"
