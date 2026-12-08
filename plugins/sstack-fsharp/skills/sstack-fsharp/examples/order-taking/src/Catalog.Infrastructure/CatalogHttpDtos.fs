namespace Catalog.Infrastructure

open SharedKernel
open Catalog.Domain.Common
open Catalog.Domain.RegisterProduct
open Catalog.Domain.QuotePrice

// HTTP の入力・出力 DTO と、ドメイン型との変換（ルール8）。カタログの外には公開しない。

[<CLIMutable>]
type RegisterProductRequest =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      Publish: bool }

[<CLIMutable>]
type QuoteLineRequest =
    { ProductCode: string
      Quantity: decimal }

[<CLIMutable>]
type QuoteRequest = { Lines: QuoteLineRequest array }

type QuoteLineDto =
    { ProductCode: string
      Name: string
      Quantity: int
      LineTotal: decimal }

type PriceQuoteDto =
    { Lines: QuoteLineDto array
      Subtotal: decimal
      Discount: decimal
      Total: decimal }

/// 画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない）
type ProductListItemDto =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      IsPublished: bool }

type CatalogErrorDto =
    { Code: string
      Message: string
      FieldName: string }

module CatalogHttpDtos =

    let toUnvalidatedProduct (request: RegisterProductRequest) : UnvalidatedProduct =
        { UnvalidatedProduct.ProductCode = request.ProductCode
          Name = request.Name
          UnitPrice = request.UnitPrice
          Publish = request.Publish }

    let toUnvalidatedLines (request: QuoteRequest) : UnvalidatedQuoteLine list =
        if obj.ReferenceEquals(request.Lines, null) then
            []
        else
            request.Lines
            |> Array.toList
            |> List.map (fun line ->
                { UnvalidatedQuoteLine.ProductCode = line.ProductCode
                  Quantity = line.Quantity })

    let fromProduct (product: Product) : ProductListItemDto =
        { ProductListItemDto.ProductCode = CatalogProductCode.value product.Code
          Name = ProductName.value product.Name
          UnitPrice = UnitPrice.value product.UnitPrice
          IsPublished = ProductAccessPolicy.isOrderable product.Visibility }

    let fromQuote (quote: PriceQuote) : PriceQuoteDto =
        { PriceQuoteDto.Lines =
            quote.Lines
            |> NonEmptyList.toList
            |> List.map (fun line ->
                { QuoteLineDto.ProductCode = CatalogProductCode.value line.ProductCode
                  Name = ProductName.value line.Name
                  Quantity = QuoteQuantity.value line.Quantity
                  LineTotal = Money.value line.LineTotal })
            |> List.toArray
          Subtotal = Money.value quote.Subtotal
          Discount = Money.value quote.Discount
          Total = Money.value quote.Total }
