module OrderTaking.Api.Program

open System
open System.Threading.Tasks
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open OrderTaking.Common
open OrderTaking.PlaceOrder
open OrderTaking.Catalog

[<EntryPoint>]
let main args =
    let builder = WebApplication.CreateBuilder(args)
    let app = builder.Build()

    // 合成ルート: ワークフローに依存（I/O）を部分適用して組み立てる（ルール7）
    let catalogStore = ProductStore() // 本番では DB 接続

    let placeOrder: PlaceOrderWorkflow =
        Implementation.placeOrder
            (CatalogAdapter.checkProductCodeExists catalogStore) // 他のコンテキストは腐敗防止層経由（ルール12）
            FakeAddressService.check
            (CatalogAdapter.getProductPrice catalogStore)
            (fun order -> HtmlString $"<p>ご注文 {OrderId.value order.OrderId} を承りました。</p>")
            FakeEmailService.send

    // カタログ: 読み取りと単純な CRUD はワークフローにせず、直接呼ぶ（ルール11）
    app.MapGet("/products", Func<IResult>(fun () -> Results.Ok(ProductQueries.list catalogStore |> List.toArray)))
    |> ignore

    app.MapGet(
        "/products/{code}",
        Func<string, IResult>(fun code ->
            match ProductQueries.findByCode catalogStore code with
            | Some product -> Results.Ok(product)
            | None -> Results.NotFound())
    )
    |> ignore

    app.MapPut(
        "/products",
        Func<UpsertProductRequest, IResult>(fun request ->
            match ProductCommands.upsert catalogStore request with
            | Ok() -> Results.NoContent()
            | Error errors -> Results.BadRequest(errors |> List.toArray))
    )
    |> ignore

    // 注文: 業務ルールのある処理なのでワークフロー
    // I/O → 純粋なドメイン処理 → I/O の順に並べる
    app.MapPost(
        "/orders",
        Func<OrderFormDto, Task<IResult>>(fun form ->
            task {
                let! result = placeOrder (OrderFormDto.toUnvalidatedOrder form) |> Async.StartAsTask

                return
                    match result with
                    | Ok events -> Results.Ok(events |> List.map PlaceOrderEventDto.fromDomain |> List.toArray)
                    | Error error -> Results.BadRequest(PlaceOrderErrorDto.fromDomain error)
            })
    )
    |> ignore

    app.Run()
    0
