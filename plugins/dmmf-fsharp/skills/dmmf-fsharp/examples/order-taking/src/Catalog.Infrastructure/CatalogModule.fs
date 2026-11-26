/// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。
module Catalog.Infrastructure.CatalogModule

open System
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Routing
open Catalog.Contracts
open Catalog.Domain.RegisterProduct
open Catalog.Domain.QuotePrice

/// カタログ コンテキストを組み立てた結果
type CatalogServices =
    { Store: ProductStore
      /// 他のコンテキストにはこれ（Contracts の形）だけを渡す
      Queries: CatalogQueries
      RegisterProduct: RegisterProductWorkflow
      QuotePrice: QuotePriceWorkflow }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる
let compose () : CatalogServices =
    let store = ProductStore() // 本番では DB 接続

    { Store = store
      Queries = ProductQueries.create store
      RegisterProduct =
        Catalog.Domain.RegisterProduct.Implementation.registerProduct (fun code ->
            store.TryFind(Catalog.Domain.Common.CatalogProductCode.value code) |> Option.isSome)
      QuotePrice =
        Catalog.Domain.QuotePrice.Implementation.quotePrice (fun code ->
            store.TryFind(Catalog.Domain.Common.CatalogProductCode.value code)
            |> Option.map ProductMapping.toDomain) }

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
    // 薄いクエリ: ワークフローにせず直接返す。ただし Actor を渡してポリシーを必ず通す
    app.MapGet(
        "/products",
        Func<HttpRequest, IResult>(fun request ->
            Results.Ok(ProductQueries.listFor catalog.Store (ActorResolver.fromRequest request) |> List.toArray))
    )
    |> ignore

    app.MapGet(
        "/products/{code}",
        Func<string, HttpRequest, IResult>(fun code request ->
            match ProductQueries.findFor catalog.Store (ActorResolver.fromRequest request) code with
            | Some product -> Results.Ok(product)
            | None -> Results.NotFound())
    )
    |> ignore

    // コマンドのワークフロー: 読み込み → 純粋な処理 → 書き込み
    app.MapPost(
        "/products",
        Func<RegisterProductRequest, HttpRequest, IResult>(fun body request ->
            let command =
                { RegisterProductCommand.Actor = ActorResolver.fromRequest request
                  Product = CatalogHttpDtos.toUnvalidatedProduct body }

            match catalog.RegisterProduct command with
            | Ok registered ->
                // 保存はワークフローの外（Infrastructure）で、ワークフローが返したイベントを受けて行う
                let record = ProductMapping.toRecord registered.Product
                catalog.Store.Save record
                Results.Created($"/products/{record.ProductCode}", ProductMapping.toContract registered)
            | Error registerError -> registerErrorResult registerError)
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
