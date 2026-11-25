module Host.Program

open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Routing
open Catalog.Infrastructure
open Ordering.Infrastructure

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder(args)
    let app = builder.Build()

    // 各コンテキストを組み立てる。他のコンテキストには Contracts の形（catalog.Queries）だけを渡す
    let catalog = CatalogModule.compose ()
    let ordering = OrderingModule.compose catalog.Queries

    let endpoints = app :> IEndpointRouteBuilder
    CatalogModule.mapEndpoints catalog endpoints |> ignore // カタログ: 読み取りと単純な CRUD（ワークフローなし）
    OrderingModule.mapEndpoints ordering endpoints |> ignore // 注文: ワークフロー

    app.Run()
    0
