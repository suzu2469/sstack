/// 保存形式・公開契約とドメイン型の変換（ルール8）
module Catalog.Infrastructure.ProductMapping

open Catalog.Contracts
open Catalog.Domain.Common
open Catalog.Domain.RegisterProduct

let toVisibility (record: ProductRecord) : ProductVisibility =
    if record.IsPublished then Published else Hidden

// 保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー
let private orFail result =
    match result with
    | Ok value -> value
    | Error error -> failwith $"保存済みの製品データが不正です: %A{error}"

let toDomain (record: ProductRecord) : Product =
    { Product.Code = CatalogProductCode.create "ProductCode" record.ProductCode |> orFail
      Name = ProductName.create "Name" record.Name |> orFail
      UnitPrice = UnitPrice.create "UnitPrice" record.UnitPrice |> orFail
      Visibility = toVisibility record }

let toRecord (product: Product) : ProductRecord =
    { ProductRecord.ProductCode = CatalogProductCode.value product.Code
      Name = ProductName.value product.Name
      UnitPrice = UnitPrice.value product.UnitPrice
      IsPublished = ProductAccessPolicy.isOrderable product.Visibility }

let toSummary (product: Product) : ProductSummary =
    { ProductSummary.ProductCode = CatalogProductCode.value product.Code
      Name = ProductName.value product.Name
      UnitPrice = UnitPrice.value product.UnitPrice }

let toContract (registered: ProductRegistered) : ProductRegisteredDto =
    let product = toRecord registered.Product

    { ProductRegisteredDto.ProductCode = product.ProductCode
      Name = product.Name
      UnitPrice = product.UnitPrice
      IsPublished = product.IsPublished }
