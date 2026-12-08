using SharedKernel;

namespace Ordering.Domain.Common;

// 注文のライフサイクル（ルール4: 状態ごとに別の型）。
// PlaceOrder と ApplyStockReservation の2つのワークフローで使うので、Common に置いている（ルール13）。
//
//   PlaceOrder → PendingStockOrder（在庫の引き当て待ち）
//                  ├ StockWasReserved → ConfirmedOrder
//                  └ StockWasShort    → CancelledOrder
//
// 在庫の引き当ては別のコンテキスト（在庫）がイベントを受けて行うので、
// 待っている間の「中途半端な状態」を、業務上の正式な状態（PendingStockOrder）として型で表す（ルール15）。

// ---- 価格計算済みの注文 ----

public sealed record PricedOrderLine(
    OrderLineId OrderLineId,
    ProductCode ProductCode,
    OrderQuantity Quantity,
    Price LinePrice);

/// <summary>価格計算済みの注文。明細は1つ以上（明細のない注文は受け付けない）</summary>
public sealed record PricedOrder(
    OrderId OrderId,
    CustomerInfo CustomerInfo,
    Address ShippingAddress,
    Address BillingAddress,
    BillingAmount AmountToBill,
    NonEmptyList<PricedOrderLine> Lines);

// ---- 注文の状態 ----

/// <summary>在庫の引き当て待ち</summary>
public sealed record PendingStockOrder(PricedOrder Order);

/// <summary>確定（在庫を引き当て済み）</summary>
public sealed record ConfirmedOrder(PricedOrder Order);

/// <summary>取り消し（在庫が足りなかった）</summary>
public sealed record CancelledOrder(PricedOrder Order, IReadOnlyList<ProductCode> ShortProducts);

public union OrderState(PendingStockOrder, ConfirmedOrder, CancelledOrder)
{
    public OrderId OrderId => this switch
    {
        PendingStockOrder o => o.Order.OrderId,
        ConfirmedOrder o => o.Order.OrderId,
        CancelledOrder o => o.Order.OrderId,
        null => throw new System.Diagnostics.UnreachableException(),
    };
}

// ---- 依存: 注文を読み込む（ApplyStockReservation と AcknowledgeOrder の2つで使うので Common に置く。ルール13） ----

/// <summary>注文の今の状態を読み込む。見つからなければ null</summary>
public delegate Task<OrderState?> FindOrder(OrderId orderId);
