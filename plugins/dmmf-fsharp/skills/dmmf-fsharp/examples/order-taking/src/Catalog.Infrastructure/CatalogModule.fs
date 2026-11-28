/// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。
module Catalog.Infrastructure.CatalogModule

open System
open System.Threading.Tasks
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Routing
open Catalog.Contracts
open Catalog.Domain.Common
open Catalog.Domain.RegisterProduct
open Catalog.Domain.QuotePrice

/// カタログ コンテキストを組み立てた結果
type CatalogServices =
    { Store: ProductStore
      /// 他のコンテキストにはこれ（Contracts の形）だけを渡す
      Queries: CatalogQueries
      RegisterProduct: RegisterProductWorkflow
      QuotePrice: QuotePriceWorkflow
      /// 薄いクエリ（ドメインの関数に読み込みを部分適用したもの）
      ListProducts: Actor -> Product list
      FindProduct: Actor -> CatalogProductCode -> Product option }

/// 合成ルート（ルール7）: ワークフローと薄いクエリに依存（I/O）を部分適用して組み立てる
let compose () : CatalogServices =
    let store = ProductStore() // 本番では DB 接続
    let loadProduct = ProductStorage.loadProduct store

    { Store = store
      Queries = CatalogContract.queries (Catalog.Domain.ProductQueries.findOrderable loadProduct)
      RegisterProduct =
        Catalog.Domain.RegisterProduct.Implementation.registerProduct
            (ProductStorage.productCodeExists store)
            (ProductStorage.saveProduct store)
      QuotePrice = Catalog.Domain.QuotePrice.Implementation.quotePrice loadProduct
      ListProducts = Catalog.Domain.ProductQueries.listVisible (ProductStorage.loadProducts store)
      FindProduct = Catalog.Domain.ProductQueries.findVisible loadProduct }

let private error code message fieldName : CatalogErrorDto =
    { Code = code
      Message = message
      FieldName = fieldName }

let private registerErrorResult (registerError: RegisterProductError) : IResult =
    match registerError with
    | RegisterProductError.NotAuthorized reason ->
        Results.Json(error "NotAuthorized" reason null, statusCode = StatusCodes.Status403Forbidden)
    | RegisterProductError.Validation e -> Results.BadRequest(error "ValidationError" e.Message e.FieldName)
    | RegisterProductError.DuplicateProductCode code ->
        Results.Conflict(error "DuplicateProductCode" $"製品コード {code} は登録済みです" "ProductCode")

let private quoteErrorResult (quoteError: QuotePriceError) : IResult =
    match quoteError with
    | QuotePriceError.Validation e -> Results.BadRequest(error "ValidationError" e.Message e.FieldName)
    | QuotePriceError.ProductNotFound code ->
        Results.NotFound(error "ProductNotFound" $"製品 {code} が見つかりません" "ProductCode")

let mapEndpoints (catalog: CatalogServices) (app: IEndpointRouteBuilder) : IEndpointRouteBuilder =
    // HTTP の入口でするのは、DTO の変換・ワークフローやクエリの呼び出し・応答への変換だけ（ルール8）

    // 薄いクエリ: 見てよいものの絞り込みはドメインの関数が行う（ルール11）
    app.MapGet(
        "/products",
        Func<HttpRequest, IResult>(fun request ->
            Results.Ok(
                catalog.ListProducts(ActorResolver.fromRequest request)
                |> List.map CatalogHttpDtos.fromProduct
                |> List.toArray
            ))
    )
    |> ignore

    app.MapGet(
        "/products/{code}",
        Func<string, HttpRequest, IResult>(fun code request ->
            let product =
                match CatalogProductCode.create "ProductCode" code with
                | Ok productCode -> catalog.FindProduct (ActorResolver.fromRequest request) productCode
                | Error _ -> None

            match product with
            | Some found -> Results.Ok(CatalogHttpDtos.fromProduct found)
            | None -> Results.NotFound())
    )
    |> ignore

    // コマンドのワークフロー: 読み込み → 判断 → 保存 までをワークフローが行う
    app.MapPost(
        "/products",
        Func<RegisterProductRequest, HttpRequest, Task<IResult>>(fun body request ->
            task {
                let command =
                    { RegisterProductCommand.Actor = ActorResolver.fromRequest request
                      Product = CatalogHttpDtos.toUnvalidatedProduct body }

                let! result = catalog.RegisterProduct command |> Async.StartAsTask

                return
                    match result with
                    | Ok registered ->
                        Results.Created(
                            $"/products/{CatalogProductCode.value registered.Product.Code}",
                            ProductMapping.toContract registered
                        )
                    | Error registerError -> registerErrorResult registerError
            })
    )
    |> ignore

    // クエリのワークフロー: 状態は変えないが、検証・可視性・割引のルールがある
    app.MapPost(
        "/products/quote",
        Func<QuoteRequest, HttpRequest, IResult>(fun body request ->
            let query =
                { QuotePriceQuery.Actor = ActorResolver.fromRequest request
                  Lines = CatalogHttpDtos.toUnvalidatedLines body }

            match catalog.QuotePrice query with
            | Ok quote -> Results.Ok(CatalogHttpDtos.fromQuote quote)
            | Error quoteError -> quoteErrorResult quoteError)
    )
    |> ignore

    app
