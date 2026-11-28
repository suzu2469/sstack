namespace Ordering.Domain.PlaceOrder

open Ordering.Domain.Common
open SharedKernel

// ルール4: ライフサイクルの状態ごとに別の型にする
// UnvalidatedOrder → ValidatedOrder → PricedOrder
// ValidatedOrder はワークフローの途中でしか使わないので internal。

type internal ValidatedOrderLine =
    { OrderLineId: OrderLineId
      ProductCode: ProductCode
      Quantity: OrderQuantity }

type internal ValidatedOrder =
    { OrderId: OrderId
      CustomerInfo: CustomerInfo
      ShippingAddress: Address
      BillingAddress: Address
      Lines: ValidatedOrderLine list }

// ルール5: 各ステップも関数の型として先に宣言する（設計段階ではここまで書いて確認を取る）

type internal ValidateOrder =
    CheckProductCodeExists -> CheckAddressExists -> UnvalidatedOrder -> Async<Result<ValidatedOrder, ValidationError>>

type internal PriceOrder =
    GetProductPrice -> ValidatedOrder -> Result<PricedOrder, PricingError>

type internal AcknowledgeOrder =
    CreateOrderAcknowledgmentLetter -> SendOrderAcknowledgment -> PricedOrder -> Async<OrderAcknowledgmentSent option>

/// 保存と一緒に記録する（他のコンテキストに知らせる）イベントを作る
type internal CreateEvents = PricedOrder -> PlaceOrderEvent list
