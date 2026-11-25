/// カタログ コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。
module Catalog.Infrastructure.CatalogModule

open System
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Routing
open Catalog.Contracts
open Catalog.Infrastructure.ProductCommands

/// カタログ コンテキストを組み立てた結果
type CatalogServices =
    { Store: ProductStore
      /// 他のコンテキストにはこれ（Contracts の形）だけを渡す
      Queries: CatalogQueries }

let compose () : CatalogServices =
    let store = ProductStore() // 本番では DB 接続

    { Store = store
      Queries = ProductQueries.create store }

/// 読み取りと単純な CRUD はワークフローにせず、エンドポイントから直接呼ぶ（ルール11）
let mapEndpoints (catalog: CatalogServices) (app: IEndpointRouteBuilder) : IEndpointRouteBuilder =
    app.MapGet("/products", Func<IResult>(fun () -> Results.Ok(catalog.Queries.ListAll() |> List.toArray)))
    |> ignore

    app.MapGet(
        "/products/{code}",
        Func<string, IResult>(fun code ->
            match catalog.Queries.FindByCode code with
            | Some product -> Results.Ok(product)
            | None -> Results.NotFound())
    )
    |> ignore

    app.MapPut(
        "/products",
        Func<UpsertProductRequest, IResult>(fun request ->
            match upsert catalog.Store request with
            | Ok() -> Results.NoContent()
            | Error errors -> Results.BadRequest(errors |> List.toArray))
    )
    |> ignore

    app
