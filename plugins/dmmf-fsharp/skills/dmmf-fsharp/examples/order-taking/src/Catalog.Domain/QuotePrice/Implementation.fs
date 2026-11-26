/// EnsureNotEmpty → 各行を priceLine（検証・見てよいか・行の金額） → createQuote（割引）
module Catalog.Domain.QuotePrice.Implementation

open FsToolkit.ErrorHandling
open SharedKernel
open Catalog.Domain.Common

// 業務ルール: 小計が 1000 以上なら 5% 引き
let private discountThreshold = 1000m
let private discountPercent = 5

let private ensureNotEmpty (lines: UnvalidatedQuoteLine list) : Result<unit, QuotePriceError> =
    if List.isEmpty lines then
        Error(QuotePriceError.Validation { FieldName = "Lines"; Message = "見積もる製品を1つ以上指定してください" })
    else
        Ok()

// 見てはいけない製品は「存在しない」と同じ扱いにする（存在そのものを漏らさない）
let private findVisibleProduct (findProduct: FindProduct) (actor: Actor) code : Result<Product, QuotePriceError> =
    match findProduct code with
    | Some product when ProductAccessPolicy.canView actor product.Visibility -> Ok product
    | Some _
    | None -> Error(QuotePriceError.ProductNotFound(CatalogProductCode.value code))

let private priceLine (findProduct: FindProduct) (actor: Actor) (line: UnvalidatedQuoteLine) =
    result {
        let! code = CatalogProductCode.create "ProductCode" line.ProductCode |> Result.mapError QuotePriceError.Validation
        let! quantity = QuoteQuantity.create "Quantity" line.Quantity |> Result.mapError QuotePriceError.Validation
        let! product = findVisibleProduct findProduct actor code

        return
            { QuoteLine.ProductCode = product.Code
              Name = product.Name
              Quantity = quantity
              LineTotal = Money.lineTotal product.UnitPrice quantity }
    }

let private createQuote (lines: QuoteLine list) : PriceQuote =
    let subtotal = lines |> List.map (fun line -> line.LineTotal) |> Money.sum

    let discount =
        if Money.value subtotal >= discountThreshold then Money.percent discountPercent subtotal else Money.zero

    { Lines = lines
      Subtotal = subtotal
      Discount = discount
      Total = subtotal |> Money.minus discount }

let quotePrice (findProduct: FindProduct) : QuotePriceWorkflow =
    fun query ->
        result {
            do! ensureNotEmpty query.Lines
            let! lines = query.Lines |> List.traverseResultM (priceLine findProduct query.Actor)
            return createQuote lines
        }
