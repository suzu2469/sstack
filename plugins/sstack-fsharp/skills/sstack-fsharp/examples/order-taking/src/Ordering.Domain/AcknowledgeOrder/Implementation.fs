/// 読み込み → 判断 → 送信 → 保存
module Ordering.Domain.AcknowledgeOrder.Implementation

open FsToolkit.ErrorHandling
open Ordering.Domain.Common

let acknowledgeOrder
    (findOrder: FindOrder)
    (wasAcknowledged: WasAcknowledged)
    (createLetter: CreateOrderAcknowledgmentLetter)
    (sendAcknowledgment: SendOrderAcknowledgment)
    (saveAcknowledgment: SaveAcknowledgment)
    : AcknowledgeOrderWorkflow =
    fun command ->
        asyncResult {
            let! found = findOrder command.OrderId |> Async.map Ok
            let! state = found |> Result.requireSome (AcknowledgeOrderError.OrderNotFound command.OrderId)

            // 業務ルール: 確認メールは注文ごとに1回だけ送る
            let! alreadySent = wasAcknowledged command.OrderId |> Async.map Ok

            if alreadySent then
                return AcknowledgeOrderResult.AlreadyAcknowledged
            else
                // 確定・取り消しのどの状態でも、受け付けた注文の確認メールは送る
                let order = OrderState.pricedOrder state

                let acknowledgment: OrderAcknowledgment =
                    { EmailAddress = order.CustomerInfo.EmailAddress
                      Letter = createLetter order }

                let! sendResult = sendAcknowledgment acknowledgment |> Async.map Ok

                match sendResult with
                | Sent ->
                    let sent: OrderAcknowledgmentSent =
                        { OrderId = order.OrderId
                          EmailAddress = order.CustomerInfo.EmailAddress }

                    do! saveAcknowledgment sent |> Async.map Ok
                    return AcknowledgeOrderResult.AcknowledgmentSent sent
                | NotSent -> return AcknowledgeOrderResult.NotSent
        }
