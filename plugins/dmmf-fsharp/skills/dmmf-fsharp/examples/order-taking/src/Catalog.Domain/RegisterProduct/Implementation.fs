/// Authorize → Validate → EnsureUnique → Save（製品コードがまだ登録されていないときだけ追加）→ ProductRegistered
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

// 業務ルール: 登録した製品は上書きしない。ステップ3を通った後で、同時に進んだ登録が先に保存していたら、
// ステップ3と同じ「登録済みの製品コード」で終わる（何も保存していないので、イベントも出さない）
let private ensureAdded code (saved: SaveProductResult) : Result<unit, RegisterProductError> =
    match saved with
    | SaveProductResult.Added -> Ok()
    | SaveProductResult.AlreadyRegistered ->
        Error(RegisterProductError.DuplicateProductCode(CatalogProductCode.value code))

let registerProduct (productCodeExists: ProductCodeExists) (saveProduct: SaveProduct) : RegisterProductWorkflow =
    fun command ->
        asyncResult {
            do! authorize command.Actor
            let! product = validateProduct command.Product |> Result.mapError RegisterProductError.Validation
            do! ensureUnique productCodeExists product.Code
            let! saved = saveProduct product |> Async.map Ok
            do! ensureAdded product.Code saved
            return { ProductRegistered.Product = product }
        }
