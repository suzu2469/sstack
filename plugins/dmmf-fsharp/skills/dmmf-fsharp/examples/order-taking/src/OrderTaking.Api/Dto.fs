namespace OrderTaking.Api

open OrderTaking.Common
open OrderTaking.PlaceOrder

// ルール8: 外部とのやり取りは DTO で行い、ドメイン型との変換は境界（この層）で行う。
// DTO はシリアライズのためのただの入れ物（CLIMutable、プリミティブと配列だけ）で、ドメインのルールは持たせない。

// ---- 入力 DTO → 未検証のドメイン型（常に成功する変換。検証はドメインで行う） ----

[<CLIMutable>]
type CustomerInfoDto =
    { FirstName: string
      LastName: string
      EmailAddress: string }

[<CLIMutable>]
type AddressDto =
    { AddressLine1: string
      AddressLine2: string
      City: string
      ZipCode: string }

[<CLIMutable>]
type OrderLineDto =
    { OrderLineId: string
      ProductCode: string
      Quantity: decimal }

[<CLIMutable>]
type OrderFormDto =
    { OrderId: string
      CustomerInfo: CustomerInfoDto
      ShippingAddress: AddressDto
      BillingAddress: AddressDto
      Lines: OrderLineDto array }

module OrderFormDto =

    // JSON に項目がないと CLIMutable のレコードでも null になるので、ここで吸収する
    let private orNull (value: 'T) : 'T option =
        if obj.ReferenceEquals(value, null) then None else Some value

    let private toUnvalidatedCustomerInfo (dto: CustomerInfoDto) =
        match orNull dto with
        | Some dto ->
            { UnvalidatedCustomerInfo.FirstName = dto.FirstName
              LastName = dto.LastName
              EmailAddress = dto.EmailAddress }
        | None ->
            { UnvalidatedCustomerInfo.FirstName = null
              LastName = null
              EmailAddress = null }

    let private toUnvalidatedAddress (dto: AddressDto) =
        match orNull dto with
        | Some dto ->
            { UnvalidatedAddress.AddressLine1 = dto.AddressLine1
              AddressLine2 = dto.AddressLine2
              City = dto.City
              ZipCode = dto.ZipCode }
        | None ->
            { UnvalidatedAddress.AddressLine1 = null
              AddressLine2 = null
              City = null
              ZipCode = null }

    let private toUnvalidatedOrderLine (dto: OrderLineDto) =
        { UnvalidatedOrderLine.OrderLineId = dto.OrderLineId
          ProductCode = dto.ProductCode
          Quantity = dto.Quantity }

    let toUnvalidatedOrder (dto: OrderFormDto) : UnvalidatedOrder =
        { UnvalidatedOrder.OrderId = dto.OrderId
          CustomerInfo = toUnvalidatedCustomerInfo dto.CustomerInfo
          ShippingAddress = toUnvalidatedAddress dto.ShippingAddress
          BillingAddress = toUnvalidatedAddress dto.BillingAddress
          Lines =
            match orNull dto.Lines with
            | Some lines -> lines |> Array.toList |> List.map toUnvalidatedOrderLine
            | None -> [] }

// ---- ドメイン型 → 出力 DTO（常に成功する変換） ----

type PlaceOrderEventDto = { Type: string; Data: obj }

module PlaceOrderEventDto =

    let fromDomain (domainEvent: PlaceOrderEvent) : PlaceOrderEventDto =
        match domainEvent with
        | OrderPlaced order ->
            { Type = "OrderPlaced"
              Data =
                box
                    {| OrderId = OrderId.value order.OrderId
                       AmountToBill = BillingAmount.value order.AmountToBill
                       Lines =
                        order.Lines
                        |> List.map (fun line ->
                            {| OrderLineId = OrderLineId.value line.OrderLineId
                               ProductCode = ProductCode.value line.ProductCode
                               Quantity = OrderQuantity.value line.Quantity
                               LinePrice = Price.value line.LinePrice |})
                        |> List.toArray |} }
        | BillableOrderPlaced event ->
            { Type = "BillableOrderPlaced"
              Data =
                box
                    {| OrderId = OrderId.value event.OrderId
                       AmountToBill = BillingAmount.value event.AmountToBill |} }
        | AcknowledgmentSent event ->
            { Type = "OrderAcknowledgmentSent"
              Data =
                box
                    {| OrderId = OrderId.value event.OrderId
                       EmailAddress = EmailAddress.value event.EmailAddress |} }

type PlaceOrderErrorDto =
    { Code: string
      Message: string
      FieldName: string }

module PlaceOrderErrorDto =

    let fromDomain (error: PlaceOrderError) : PlaceOrderErrorDto =
        match error with
        | Validation e ->
            { Code = "ValidationError"
              Message = e.Message
              FieldName = e.FieldName }
        | Pricing(PricingError message) ->
            { Code = "PricingError"
              Message = message
              FieldName = null }
