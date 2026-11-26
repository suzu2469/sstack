/// 注文コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。
module Ordering.Infrastructure.OrderingModule

open System
open System.Threading.Tasks
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open Microsoft.AspNetCore.Routing
open Messaging
open Catalog.Contracts
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Domain.ApplyStockReservation

/// 注文コンテキストを組み立てた結果
type OrderingServices =
    { Database: OrderingDatabase
      /// 注文を受け付けて保存する（ワークフロー + 保存とアウトボックスへの記録）
      PlaceOrder: UnvalidatedOrder -> Async<Result<PlaceOrderEvent list, PlaceOrderError>>
      ApplyStockReservation: ApplyStockReservationWorkflow
      /// アウトボックス（配信の対象）
      Outbox: OutboxSource
      /// 他のコンテキストのイベントを受け取るハンドラー（ルール15）
      Handlers: MessageHandler list }

/// 読み込み → 純粋なワークフロー → 書き込み（ルール7・15）。
/// 注文の保存（引き当て待ち）と、公開イベントのアウトボックスへの記録を、1つのトランザクションで行う。
/// 在庫の引き当ては、コミット後に OrderPlaced を受け取った在庫コンテキストが行う。
let private placeOrderAndSave (database: OrderingDatabase) (placeOrder: PlaceOrderWorkflow) (order: UnvalidatedOrder) =
    async {
        let! result = placeOrder order

        match result with
        | Ok events ->
            database.Commit
                [ for domainEvent in events do
                      match domainEvent with
                      | OrderPlaced pricedOrder -> yield SaveOrder(PendingStock pricedOrder)
                      | BillableOrderPlaced _
                      | AcknowledgmentSent _ -> ()

                      yield AddToOutbox((EventMapping.toContract domainEvent).Data) ]
        | Error _ -> ()

        return result
    }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる。
/// 他のコンテキストからは Contracts の形（CatalogQueries）だけを受け取る（ルール12）。
let compose (catalog: CatalogQueries) : OrderingServices =
    let database = OrderingDatabase() // 本番では DB 接続

    let placeOrder =
        Ordering.Domain.PlaceOrder.Implementation.placeOrder
            (CatalogAdapter.checkProductCodeExists catalog)
            FakeAddressService.check
            (CatalogAdapter.getProductPrice catalog)
            (fun order -> HtmlString $"<p>ご注文 {OrderId.value order.OrderId} を承りました。</p>")
            FakeEmailService.send

    let applyStockReservation = Ordering.Domain.ApplyStockReservation.Implementation.applyStockReservation

    { Database = database
      PlaceOrder = placeOrderAndSave database placeOrder
      ApplyStockReservation = applyStockReservation
      Outbox = database.Outbox
      Handlers = StockReservationHandlers.create database applyStockReservation }

let mapEndpoints (ordering: OrderingServices) (app: IEndpointRouteBuilder) : IEndpointRouteBuilder =
    // 業務ルールのある処理なのでワークフロー（ルール11）
    // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
    app.MapPost(
        "/orders",
        Func<OrderFormDto, Task<IResult>>(fun form ->
            task {
                let! result = ordering.PlaceOrder(OrderFormDto.toUnvalidatedOrder form) |> Async.StartAsTask

                return
                    match result with
                    | Ok events ->
                        Results.Accepted(value = (events |> List.map EventMapping.toContract |> List.toArray))
                    | Error error -> Results.BadRequest(EventMapping.toErrorDto error)
            })
    )
    |> ignore

    app
