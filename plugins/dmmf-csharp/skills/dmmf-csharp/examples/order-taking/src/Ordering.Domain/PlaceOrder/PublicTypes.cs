using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.PlaceOrder;

// =====================================================================
// 「注文を受け付ける」ワークフローの公開型
// 作業手順の1ステップ目では、このファイルと InternalTypes.cs だけを書いて確認を取る。
// =====================================================================

// ---- 入力: 未検証の注文 ----
// 外部から来たままの値なので、ここだけはプリミティブ（string? など）を許す。

public sealed record UnvalidatedCustomerInfo(string? FirstName, string? LastName, string? EmailAddress);

public sealed record UnvalidatedAddress(string? AddressLine1, string? AddressLine2, string? City, string? ZipCode);

public sealed record UnvalidatedOrderLine(string? OrderLineId, string? ProductCode, decimal Quantity);

public sealed record UnvalidatedOrder(
    string? OrderId,
    UnvalidatedCustomerInfo CustomerInfo,
    UnvalidatedAddress ShippingAddress,
    UnvalidatedAddress BillingAddress,
    IReadOnlyList<UnvalidatedOrderLine> Lines);

// ---- 価格計算済みの注文（イベントに載せるので公開） ----

public sealed record PricedOrderLine(
    OrderLineId OrderLineId,
    ProductCode ProductCode,
    OrderQuantity Quantity,
    Price LinePrice);

public sealed record PricedOrder(
    OrderId OrderId,
    CustomerInfo CustomerInfo,
    Address ShippingAddress,
    Address BillingAddress,
    BillingAmount AmountToBill,
    IReadOnlyList<PricedOrderLine> Lines);

// ---- 出力: ドメインイベント ----

public sealed record OrderPlaced(PricedOrder Order);

public sealed record BillableOrderPlaced(OrderId OrderId, Address BillingAddress, BillingAmount AmountToBill);

public sealed record OrderAcknowledgmentSent(OrderId OrderId, EmailAddress EmailAddress);

public union PlaceOrderEvent(OrderPlaced, BillableOrderPlaced, OrderAcknowledgmentSent);

// ---- エラー ----

public sealed record PricingError(string Message);

public union PlaceOrderError(ValidationError, PricingError);

// ---- ワークフロー本体の型 ----

public delegate Task<Result<IReadOnlyList<PlaceOrderEvent>, PlaceOrderError>> PlaceOrderWorkflow(
    UnvalidatedOrder order);

// ---- 依存（I/O）: 関数の型として定義し、合成ルートから渡す（ルール7） ----

public delegate bool CheckProductCodeExists(ProductCode productCode);

public sealed record CheckedAddress(string? AddressLine1, string? AddressLine2, string? City, string? ZipCode);

public sealed record AddressInvalidFormat;
public sealed record AddressNotFound;
public union AddressValidationError(AddressInvalidFormat, AddressNotFound);

public delegate Task<Result<CheckedAddress, AddressValidationError>> CheckAddressExists(UnvalidatedAddress address);

public delegate Price GetProductPrice(ProductCode productCode);

public sealed record HtmlString(string Value);

public sealed record OrderAcknowledgment(EmailAddress EmailAddress, HtmlString Letter);

public delegate HtmlString CreateOrderAcknowledgmentLetter(PricedOrder order);

public sealed record Sent;
public sealed record NotSent;
public union SendResult(Sent, NotSent);

public delegate Task<SendResult> SendOrderAcknowledgment(OrderAcknowledgment acknowledgment);
