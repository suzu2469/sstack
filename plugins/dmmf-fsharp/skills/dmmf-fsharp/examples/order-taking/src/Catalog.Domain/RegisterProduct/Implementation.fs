/// Authorize → Validate → EnsureUnique → Save → ProductRegistered
module Catalog.Domain.RegisterProduct.Implementation

open FsToolkit.ErrorHandling
open Catalog.Domain.Common

// 権限の確認は業務ルールなので、ワークフローの最初のステップにする
let private authorize (actor: Actor) : Result<unit, RegisterProductError> =
    if ProductAccessPolicy.canManageProducts actor then
        Ok()
    else
        Error(RegisterProductError.NotAuthorized "製品を登録できるのはカタログ管理者だけです")

let private validateProduct (input: UnvalidatedProduct) =
    result {
        let! code = CatalogProductCode.create "ProductCode" input.ProductCode
        let! name = ProductName.create "Name" input.Name
        let! unitPrice = UnitPrice.create "UnitPrice" input.UnitPrice

        return
            { Product.Code = code
              Name = name
              UnitPrice = unitPrice
              Visibility = if input.Publish then Published else Hidden }
    }

let private ensureUnique (productCodeExists: ProductCodeExists) code : Result<unit, RegisterProductError> =
    if productCodeExists code then
        Error(RegisterProductError.DuplicateProductCode(CatalogProductCode.value code))
    else
        Ok()

let registerProduct (productCodeExists: ProductCodeExists) (saveProduct: SaveProduct) : RegisterProductWorkflow =
    fun command ->
        asyncResult {
            do! authorize command.Actor
            let! product = validateProduct command.Product |> Result.mapError RegisterProductError.Validation
            do! ensureUnique productCodeExists product.Code
            do! saveProduct product |> Async.map Ok
            return { ProductRegistered.Product = product }
        }
