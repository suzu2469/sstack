using Ordering.Domain.Common;

namespace Ordering.Domain.PlaceOrder;

// ルール4: ライフサイクルの状態ごとに別の型にする
// UnvalidatedOrder → ValidatedOrder → PricedOrder
// ValidatedOrder はワークフローの途中でしか使わないので internal。

internal sealed record ValidatedOrderLine(
    OrderLineId OrderLineId,
    ProductCode ProductCode,
    OrderQuantity Quantity);

internal sealed record ValidatedOrder(
    OrderId OrderId,
    CustomerInfo CustomerInfo,
    Address ShippingAddress,
    Address BillingAddress,
    IReadOnlyList<ValidatedOrderLine> Lines);
