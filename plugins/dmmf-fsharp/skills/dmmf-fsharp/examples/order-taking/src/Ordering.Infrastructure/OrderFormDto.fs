namespace Ordering.Infrastructure

open Ordering.Domain.PlaceOrder

// ルール8: HTTP の入力 DTO → 未検証のドメイン型（常に成功する変換。検証はドメインで行う）
// HTTP の入力は注文コンテキストの中だけで使うので、Contracts ではなくここに置く。
// DTO は CLIMutable のレコードで、プリミティブと配列だけを持つ。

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

/// エラーの応答（HTTP の出力。注文コンテキストの中だけで使う）
type PlaceOrderErrorDto =
    { Code: string
      Message: string
      FieldName: string }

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
