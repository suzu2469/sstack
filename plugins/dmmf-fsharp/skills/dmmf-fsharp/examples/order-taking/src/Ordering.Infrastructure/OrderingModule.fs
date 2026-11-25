/// 注文コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。
module Ordering.Infrastructure.OrderingModule

open System
open System.Threading.Tasks
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Routing
open Catalog.Contracts
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder

/// 注文コンテキストを組み立てた結果（ワークフローごとに1つ）
type OrderingServices = { PlaceOrder: PlaceOrderWorkflow }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる。
/// 他のコンテキストからは Contracts の形（CatalogQueries）だけを受け取る（ルール12）。
let compose (catalog: CatalogQueries) : OrderingServices =
    { PlaceOrder =
        Implementation.placeOrder
            (CatalogAdapter.checkProductCodeExists catalog)
            FakeAddressService.check
            (CatalogAdapter.getProductPrice catalog)
            (fun order -> HtmlString $"<p>ご注文 {OrderId.value order.OrderId} を承りました。</p>")
            FakeEmailService.send }

let mapEndpoints (ordering: OrderingServices) (app: IEndpointRouteBuilder) : IEndpointRouteBuilder =
    // 業務ルールのある処理なのでワークフロー（ルール11）
    // I/O → 純粋なドメイン処理 → I/O の順に並べる
    app.MapPost(
        "/orders",
        Func<OrderFormDto, Task<IResult>>(fun form ->
            task {
                let! result = ordering.PlaceOrder(OrderFormDto.toUnvalidatedOrder form) |> Async.StartAsTask

                return
                    match result with
                    | Ok events -> Results.Ok(events |> List.map EventMapping.toContract |> List.toArray)
                    | Error error -> Results.BadRequest(EventMapping.toErrorDto error)
            })
    )
    |> ignore

    app
