/// EnsureNotEmpty → 各行を priceLine（検証・見積もれる製品か・行の金額） → createQuote（割引）
module Catalog.Domain.QuotePrice.Implementation

open FsToolkit.ErrorHandling
open SharedKernel
open Catalog.Domain.Common

// 業務ルール: 小計が 1000 以上なら 5% 引き（0.01 未満は切り捨て。Money.percent）
let private discountThreshold = 1000m
let private discountPercent = 5

// 見積もる明細が1つもなければ検証エラー。1つ以上あれば、ここで NonEmptyList にする（見積もりの明細も1つ以上になる）
let private ensureNotEmpty (lines: UnvalidatedQuoteLine list) : Result<NonEmptyList<UnvalidatedQuoteLine>, QuotePriceError> =
    lines
    |> NonEmptyList.ofList
    |> Result.requireSome (
        QuotePriceError.Validation { FieldName = "Lines"; Message = "見積もる製品を1つ以上指定してください" }
    )

// 見積もれるのは注文できる（公開中の）製品だけ。誰が頼んでも同じで、カタログ管理者でも非公開の製品は見積もれない。
// 非公開の製品は、ない製品と同じ「見つからない」にする（非公開の製品があることを漏らさない）
let private findOrderableProduct (findProduct: FindProduct) code : Result<Product, QuotePriceError> =
    match findProduct code with
    | Some product when ProductAccessPolicy.isOrderable product.Visibility -> Ok product
    | Some _
    | None -> Error(QuotePriceError.ProductNotFound(CatalogProductCode.value code))

let private priceLine (findProduct: FindProduct) (line: UnvalidatedQuoteLine) =
    result {
        let! code = CatalogProductCode.create "ProductCode" line.ProductCode |> Result.mapError QuotePriceError.Validation
        let! quantity = QuoteQuantity.create "Quantity" line.Quantity |> Result.mapError QuotePriceError.Validation
        let! product = findOrderableProduct findProduct code

        return
            { QuoteLine.ProductCode = product.Code
              Name = product.Name
              Quantity = quantity
              LineTotal = Money.lineTotal product.UnitPrice quantity }
    }

let private createQuote (lines: NonEmptyList<QuoteLine>) : PriceQuote =
    let subtotal =
        lines |> NonEmptyList.map (fun line -> line.LineTotal) |> NonEmptyList.toList |> Money.sum

    let discount =
        if Money.value subtotal >= discountThreshold then Money.percent discountPercent subtotal else Money.zero

    { Lines = lines
      Subtotal = subtotal
      Discount = discount
      Total = subtotal |> Money.minus discount }

let quotePrice (findProduct: FindProduct) : QuotePriceWorkflow =
    fun query ->
        result {
            let! unvalidatedLines = ensureNotEmpty query.Lines
            let! lines = unvalidatedLines |> NonEmptyList.traverseResultM (priceLine findProduct)
            return createQuote lines
        }
