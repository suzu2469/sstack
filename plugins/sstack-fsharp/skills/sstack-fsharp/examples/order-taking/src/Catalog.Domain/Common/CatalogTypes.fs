namespace Catalog.Domain.Common

open SharedKernel

// カタログ コンテキストの型。注文コンテキストの ProductCode や Price とは別物（ルール12: 意図的な重複）。

/// カタログの製品コード（"W" + 数字4桁、または "G" + 数字3桁）
type CatalogProductCode = private CatalogProductCode of string

module CatalogProductCode =
    let value (CatalogProductCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName CatalogProductCode @"^(W\d{4}|G\d{3})$" input

/// 製品名（最大100文字）
type ProductName = private ProductName of string

module ProductName =
    let value (ProductName s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName ProductName 100 input

/// 単価（0〜1000）
type UnitPrice = private UnitPrice of decimal

module UnitPrice =
    let value (UnitPrice v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName UnitPrice 0m 1000m input

/// 見積もりの数量（1〜10000の整数）
type QuoteQuantity = private QuoteQuantity of int

module QuoteQuantity =
    let value (QuoteQuantity v) = v

    let create fieldName input =
        ConstrainedType.createInt fieldName QuoteQuantity 1 10000 input

/// 金額（0以上）。操作の結果も0以上になるようにしてある
type Money = private Money of decimal

module Money =
    let value (Money v) = v

    let zero = Money 0m

    let lineTotal unitPrice quantity =
        Money(UnitPrice.value unitPrice * decimal (QuoteQuantity.value quantity))

    let sum amounts = Money(amounts |> List.sumBy value)

    /// この金額の percent %（percent は 0〜100 に丸める）。0.01 未満は切り捨てる（業務ルール）。
    /// decimal で計算するので浮動小数点の誤差は出ない（例: 1004.50 の 5% = 50.225 → 50.22、1234.56 の 5% = 61.728 → 61.72）
    let percent (percent: int) (Money v) =
        Money(System.Decimal.Floor(v * decimal (max 0 (min 100 percent))) / 100m)

    /// 差し引き（0未満にはならない）
    let minus (Money other) (Money v) = Money(max 0m (v - other))

/// 利用者 ID
type UserId = private UserId of string

module UserId =
    let value (UserId s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName UserId 50 input

/// 操作している人。権限や可視性のルールの入力になる
type Actor =
    | Anonymous
    | Customer of UserId
    | CatalogAdmin of UserId

/// 製品の公開状態
type ProductVisibility =
    | Published
    | Hidden

type Product =
    { Code: CatalogProductCode
      Name: ProductName
      UnitPrice: UnitPrice
      Visibility: ProductVisibility }
