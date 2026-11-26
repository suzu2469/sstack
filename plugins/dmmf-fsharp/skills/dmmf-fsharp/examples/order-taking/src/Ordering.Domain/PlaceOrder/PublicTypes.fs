namespace Ordering.Domain.PlaceOrder

open Ordering.Domain.Common
open SharedKernel

// =====================================================================
// 「注文を受け付ける」ワークフローの公開型
// 作業手順の1ステップ目では、このファイルと InternalTypes.fs だけを書いて確認を取る。
// =====================================================================

// ---- 入力: 未検証の注文 ----
// 外部から来たままの値なので、ここだけはプリミティブを許す。

type UnvalidatedCustomerInfo =
    { FirstName: string
      LastName: string
      EmailAddress: string }

type UnvalidatedAddress =
    { AddressLine1: string
      AddressLine2: string
      City: string
      ZipCode: string }

type UnvalidatedOrderLine =
    { OrderLineId: string
      ProductCode: string
      Quantity: decimal }

type UnvalidatedOrder =
    { OrderId: string
      CustomerInfo: UnvalidatedCustomerInfo
      ShippingAddress: UnvalidatedAddress
      BillingAddress: UnvalidatedAddress
      Lines: UnvalidatedOrderLine list }

// ---- 価格計算済みの注文（イベントに載せるので公開） ----

type PricedOrderLine =
    { OrderLineId: OrderLineId
      ProductCode: ProductCode
      Quantity: OrderQuantity
      LinePrice: Price }

type PricedOrder =
    { OrderId: OrderId
      CustomerInfo: CustomerInfo
      ShippingAddress: Address
      BillingAddress: Address
      AmountToBill: BillingAmount
      Lines: PricedOrderLine list }

// ---- 出力: ドメインイベント ----

type OrderPlaced = PricedOrder

type BillableOrderPlaced =
    { OrderId: OrderId
      BillingAddress: Address
      AmountToBill: BillingAmount }

type OrderAcknowledgmentSent =
    { OrderId: OrderId
      EmailAddress: EmailAddress }

type PlaceOrderEvent =
    | OrderPlaced of OrderPlaced
    | BillableOrderPlaced of BillableOrderPlaced
    | AcknowledgmentSent of OrderAcknowledgmentSent

// ---- エラー ----

type PricingError = PricingError of string

type PlaceOrderError =
    | Validation of ValidationError
    | Pricing of PricingError

// ---- ワークフロー本体の型 ----

type PlaceOrderWorkflow = UnvalidatedOrder -> Async<Result<PlaceOrderEvent list, PlaceOrderError>>

// ---- 依存（I/O）: 関数の型として定義し、合成ルートから渡す（ルール7） ----

type CheckProductCodeExists = ProductCode -> bool

type CheckedAddress = CheckedAddress of UnvalidatedAddress

type AddressValidationError =
    | AddressInvalidFormat
    | AddressNotFound

type CheckAddressExists = UnvalidatedAddress -> Async<Result<CheckedAddress, AddressValidationError>>

type GetProductPrice = ProductCode -> Price

type HtmlString = HtmlString of string

type OrderAcknowledgment =
    { EmailAddress: EmailAddress
      Letter: HtmlString }

type CreateOrderAcknowledgmentLetter = PricedOrder -> HtmlString

type SendResult =
    | Sent
    | NotSent

type SendOrderAcknowledgment = OrderAcknowledgment -> Async<SendResult>
