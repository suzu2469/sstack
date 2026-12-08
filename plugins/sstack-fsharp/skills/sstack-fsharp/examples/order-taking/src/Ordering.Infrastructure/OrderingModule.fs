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
      /// 注文を受け付ける（保存とアウトボックスへの記録までワークフローが行う）
      PlaceOrder: PlaceOrderWorkflow
      /// 在庫の引き当て結果を反映する（1回の呼び出しが1つのトランザクション）
      ApplyStockReservation: ApplyStockReservationWorkflow
      /// 確認メールを送る（OrderPlaced を受けて動く）
      AcknowledgeOrder: Ordering.Domain.AcknowledgeOrder.AcknowledgeOrderWorkflow
      /// アウトボックス（配信の対象）
      Outbox: OutboxSource
      /// イベントを受け取るハンドラー（他のコンテキストのイベントと、自分の OrderPlaced。ルール15）
      Handlers: MessageHandler list }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる。
/// 他のコンテキストからは Contracts の形（CatalogQueries）だけを受け取る（ルール12）。
/// メールの送信サービスは外から渡す（Host は FakeEmailService.send を渡す。テストでは受け付けない送信サービスも渡せる）。
let compose
    (catalog: CatalogQueries)
    (sendAcknowledgment: Ordering.Domain.AcknowledgeOrder.SendOrderAcknowledgment)
    (log: string -> unit)
    : OrderingServices =
    let database = OrderingDatabase() // 本番では DB 接続

    let placeOrder =
        Ordering.Domain.PlaceOrder.Implementation.placeOrder
            (CatalogAdapter.checkProductCodeExists catalog)
            FakeAddressService.check
            (CatalogAdapter.getProductPrice catalog)
            (OrderStorage.savePlacedOrder database)

    // 確認メールは外部への副作用なので、トランザクションで包まずに組み立てる（保存の依存だけが自分でトランザクションを持つ）
    let acknowledgeOrder =
        Ordering.Domain.AcknowledgeOrder.Implementation.acknowledgeOrder
            (OrderStorage.findCommittedOrder database)
            (OrderStorage.wasAcknowledged database)
            (fun order ->
                Ordering.Domain.AcknowledgeOrder.HtmlString $"<p>ご注文 {OrderId.value order.OrderId} を承りました。</p>")
            sendAcknowledgment
            (OrderStorage.saveAcknowledgment database)

    // 読み込みから保存までを1つのトランザクションにするため、トランザクションごとに依存を渡して組み立てる
    let applyStockReservationIn: StockReservationHandlers.ApplyStockReservationIn =
        fun tx ->
            Ordering.Domain.ApplyStockReservation.Implementation.applyStockReservation
                (OrderStorage.findOrder tx)
                (OrderStorage.saveResolvedOrder tx)

    { Database = database
      PlaceOrder = placeOrder
      ApplyStockReservation = fun outcome -> database.Transaction(fun tx -> applyStockReservationIn tx outcome)
      AcknowledgeOrder = acknowledgeOrder
      Outbox = database.Outbox
      Handlers =
        StockReservationHandlers.create database applyStockReservationIn log
        // 送信サービスが受け付けなかったら「あとで送り直す」と答え、OrderPlaced は配信済みにならない
        @ [ AcknowledgmentHandler.create acknowledgeOrder log ] }

let mapEndpoints (ordering: OrderingServices) (app: IEndpointRouteBuilder) : IEndpointRouteBuilder =
    // HTTP の入口でするのは、DTO の変換・ワークフローの呼び出し・応答への変換だけ（ルール8）
    // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
    // 確認メールは、コミットの後に OrderPlaced を受けた AcknowledgeOrder が送る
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
