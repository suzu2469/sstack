using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.PlaceOrder;

// ルール4: ライフサイクルの状態ごとに別の型にする
// UnvalidatedOrder → ValidatedOrder → PricedOrder
// ValidatedOrder はワークフローの途中でしか使わないので internal。
// ルール3: 明細は1つ以上なので、NonEmptyList で持つ。

internal sealed record ValidatedOrderLine(
    OrderLineId OrderLineId,
    ProductCode ProductCode,
    OrderQuantity Quantity);

internal sealed record ValidatedOrder(
    OrderId OrderId,
    CustomerInfo CustomerInfo,
    Address ShippingAddress,
    Address BillingAddress,
    NonEmptyList<ValidatedOrderLine> Lines);
