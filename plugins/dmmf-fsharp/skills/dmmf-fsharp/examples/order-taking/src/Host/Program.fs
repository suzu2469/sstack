module Host.Program

open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Routing
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Logging
open Messaging
open Catalog.Infrastructure
open Ordering.Infrastructure
open Inventory.Infrastructure

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder(args)

    // 各コンテキストを組み立てる。他のコンテキストには Contracts の形（catalog.Queries）だけを渡す
    let log (message: string) = printfn "%s" message // ドメインのエラーで処理しなかったメッセージの記録（本番では ILogger）
    let catalog = CatalogModule.compose ()
    let ordering = OrderingModule.compose catalog.Queries FakeEmailService.send log // メールの送信サービスは本番では本物に差し替える
    let inventory = InventoryModule.compose log // HTTP の入口はなく、注文のイベントを受けて動く

    // アウトボックスの配信（ルール15）: 各コンテキストのアウトボックスとハンドラーを渡す
    let outboxes = [ ordering.Outbox; inventory.Outbox ]
    let handlers = ordering.Handlers @ inventory.Handlers

    builder.Services.AddHostedService<OutboxRelayService>(fun services ->
        new OutboxRelayService(outboxes, handlers, services.GetRequiredService<ILogger<OutboxRelayService>>()))
    |> ignore

    let app = builder.Build()

    let endpoints = app :> IEndpointRouteBuilder
    CatalogModule.mapEndpoints catalog endpoints |> ignore // カタログ: 製品の登録・見積もり（ワークフロー）と製品一覧（薄いクエリ）
    OrderingModule.mapEndpoints ordering endpoints |> ignore // 注文: ワークフロー

    app.Run()
    0
