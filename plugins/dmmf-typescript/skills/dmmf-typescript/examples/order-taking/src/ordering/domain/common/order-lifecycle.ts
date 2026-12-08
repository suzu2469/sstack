import type { NonEmptyArray } from "../../../lib/non-empty-array";
import type { Address, CustomerInfo } from "./compound-types";
import type { BillingAmount, OrderId, OrderLineId, OrderQuantity, Price, ProductCode } from "./simple-types";

// 注文のライフサイクル（ルール4: 状態ごとに別の型）。
// PlaceOrder と ApplyStockReservation の2つのワークフローで使うので、common に置いている（ルール13）。
//
//   PlaceOrder → PendingStock（在庫の引き当て待ち）
//                  ├ StockWasReserved → Confirmed
//                  └ StockWasShort    → Cancelled
//
// 在庫の引き当ては別のコンテキスト（在庫）がイベントを受けて行うので、
// 待っている間の「中途半端な状態」を、業務上の正式な状態（PendingStock）として型で表す（ルール15）。

// ---- 価格計算済みの注文 ----

export type PricedOrderLine = {
  readonly orderLineId: OrderLineId;
  readonly productCode: ProductCode;
  readonly quantity: OrderQuantity;
  readonly linePrice: Price;
};

export type PricedOrder = {
  readonly orderId: OrderId;
  readonly customerInfo: CustomerInfo;
  readonly shippingAddress: Address;
  readonly billingAddress: Address;
  readonly amountToBill: BillingAmount;
  /** 明細は1つ以上 */
  readonly lines: NonEmptyArray<PricedOrderLine>;
};

// ---- 注文の状態 ----
// 保存の依存（SavePlacedOrder など）が受け取れる状態を絞れるよう、状態ごとに名前を付けておく。

/** 在庫の引き当て待ち */
export type PendingStockOrder = { readonly kind: "PendingStock"; readonly order: PricedOrder };

/** 確定（在庫を引き当て済み） */
export type ConfirmedOrder = { readonly kind: "Confirmed"; readonly order: PricedOrder };

/** 取り消し（在庫が足りなかった） */
export type CancelledOrder = {
  readonly kind: "Cancelled";
  readonly order: PricedOrder;
  readonly shortProducts: readonly ProductCode[];
};

export type OrderState = PendingStockOrder | ConfirmedOrder | CancelledOrder;

// ---- 依存: 注文を読み込む（ApplyStockReservation と AcknowledgeOrder の2つで使うので common に置く。ルール13） ----

/** 注文の今の状態を読み込む */
export type FindOrder = (orderId: OrderId) => Promise<OrderState | undefined>;
