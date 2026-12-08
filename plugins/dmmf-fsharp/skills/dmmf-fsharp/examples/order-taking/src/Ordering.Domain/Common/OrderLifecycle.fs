namespace Ordering.Domain.Common

open SharedKernel

// 注文のライフサイクル（ルール4: 状態ごとに別の型）。
// PlaceOrder と ApplyStockReservation の2つのワークフローで使うので、Common に置いている（ルール13）。
//
//   PlaceOrder → PendingStock（在庫の引き当て待ち）
//                  ├ StockWasReserved → Confirmed
//                  └ StockWasShort    → Cancelled
//
// 在庫の引き当ては別のコンテキスト（在庫）がイベントを受けて行うので、
// 待っている間の「中途半端な状態」を、業務上の正式な状態（PendingStock）として型で表す（ルール15）。

// ---- 価格計算済みの注文 ----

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
      /// 1つ以上（ルール3: 明細のない注文は型で作れない）
      Lines: NonEmptyList<PricedOrderLine> }

// ---- 注文の状態 ----
type OrderState =
    /// 在庫の引き当て待ち
    | PendingStock of PricedOrder
    /// 確定（在庫を引き当て済み）
    | Confirmed of PricedOrder
    /// 取り消し（在庫が足りなかった）
    | Cancelled of PricedOrder * shortProducts: ProductCode list

module OrderState =
    let pricedOrder (state: OrderState) : PricedOrder =
        match state with
        | PendingStock order
        | Confirmed order
        | Cancelled(order, _) -> order

// ---- 依存: 注文を読み込む（ApplyStockReservation と AcknowledgeOrder の2つで使うので Common に置く。ルール13） ----

/// 注文の今の状態を読み込む
type FindOrder = OrderId -> Async<OrderState option>
