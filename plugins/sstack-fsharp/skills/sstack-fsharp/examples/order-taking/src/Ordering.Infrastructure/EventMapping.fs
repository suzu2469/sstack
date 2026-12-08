/// ルール8: ドメイン型 → 公開契約（Contracts）や応答 DTO への変換（常に成功する）。
/// Contracts はドメインを参照できないので、変換はここ（Infrastructure）に置く。
module Ordering.Infrastructure.EventMapping

open Ordering.Contracts
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open SharedKernel

let private toLineDto (line: PricedOrderLine) : PricedOrderLineDto =
    { PricedOrderLineDto.OrderLineId = OrderLineId.value line.OrderLineId
      ProductCode = ProductCode.value line.ProductCode
      Quantity = OrderQuantity.value line.Quantity
      LinePrice = Price.value line.LinePrice }

let toContract (domainEvent: PlaceOrderEvent) : OrderingEventDto =
    match domainEvent with
    | OrderPlaced order ->
        { Type = "OrderPlaced"
          Data =
            box
                { OrderPlacedDto.OrderId = OrderId.value order.OrderId
                  AmountToBill = BillingAmount.value order.AmountToBill
                  Lines = order.Lines |> NonEmptyList.toList |> List.map toLineDto |> List.toArray } }
    | BillableOrderPlaced billable ->
        { Type = "BillableOrderPlaced"
          Data =
            box
                { BillableOrderPlacedDto.OrderId = OrderId.value billable.OrderId
                  AmountToBill = BillingAmount.value billable.AmountToBill } }

let toErrorDto (error: PlaceOrderError) : PlaceOrderErrorDto =
    match error with
    | Validation e ->
        { Code = "ValidationError"
          Message = e.Message
          FieldName = e.FieldName }
    | Pricing(PricingError message) ->
        { Code = "PricingError"
          Message = message
          FieldName = null }

/// 在庫の引き当て結果を反映したイベント → 公開契約
let stockReservationToContract (applied: Ordering.Domain.ApplyStockReservation.ApplyStockReservationEvent) : obj =
    match applied with
    | Ordering.Domain.ApplyStockReservation.OrderConfirmed order ->
        box { OrderConfirmedDto.OrderId = OrderId.value order.OrderId }
    | Ordering.Domain.ApplyStockReservation.OrderCancelled(order, shortProducts) ->
        box
            { OrderCancelledDto.OrderId = OrderId.value order.OrderId
              ShortProductCodes = shortProducts |> List.map ProductCode.value }

/// 確認メールを送ったこと → 公開契約
let acknowledgmentToContract (sent: Ordering.Domain.AcknowledgeOrder.OrderAcknowledgmentSent) : obj =
    box
        { OrderAcknowledgmentSentDto.OrderId = OrderId.value sent.OrderId
          EmailAddress = EmailAddress.value sent.EmailAddress }
