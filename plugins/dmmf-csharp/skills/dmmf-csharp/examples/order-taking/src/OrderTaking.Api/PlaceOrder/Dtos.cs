using System.Diagnostics;
using OrderTaking.Common;
using OrderTaking.PlaceOrder;

namespace OrderTaking.Api.PlaceOrder;

// ルール8: 外部とのやり取りは DTO で行い、ドメイン型との変換は境界（この層）で行う。
// DTO はシリアライズのためのただの入れ物なので、ドメインのルールは持たせない。

// ---- 入力 DTO → 未検証のドメイン型（常に成功する変換。検証はドメインで行う） ----

public sealed record CustomerInfoDto(string? FirstName, string? LastName, string? EmailAddress)
{
    public UnvalidatedCustomerInfo ToUnvalidated() => new(FirstName, LastName, EmailAddress);
}

public sealed record AddressDto(string? AddressLine1, string? AddressLine2, string? City, string? ZipCode)
{
    public UnvalidatedAddress ToUnvalidated() => new(AddressLine1, AddressLine2, City, ZipCode);
}

public sealed record OrderLineDto(string? OrderLineId, string? ProductCode, decimal Quantity)
{
    public UnvalidatedOrderLine ToUnvalidated() => new(OrderLineId, ProductCode, Quantity);
}

public sealed record OrderFormDto(
    string? OrderId,
    CustomerInfoDto? CustomerInfo,
    AddressDto? ShippingAddress,
    AddressDto? BillingAddress,
    IReadOnlyList<OrderLineDto>? Lines)
{
    public UnvalidatedOrder ToUnvalidatedOrder() => new(
        OrderId,
        CustomerInfo?.ToUnvalidated() ?? new UnvalidatedCustomerInfo(null, null, null),
        ShippingAddress?.ToUnvalidated() ?? EmptyAddress,
        BillingAddress?.ToUnvalidated() ?? EmptyAddress,
        Lines?.Select(l => l.ToUnvalidated()).ToList() ?? []);

    private static readonly UnvalidatedAddress EmptyAddress = new(null, null, null, null);
}

// ---- ドメイン型 → 出力 DTO（常に成功する変換） ----

public sealed record PricedOrderLineDto(string OrderLineId, string ProductCode, decimal Quantity, decimal LinePrice);

public sealed record OrderPlacedDto(string OrderId, decimal AmountToBill, IReadOnlyList<PricedOrderLineDto> Lines);

public sealed record BillableOrderPlacedDto(string OrderId, decimal AmountToBill);

public sealed record OrderAcknowledgmentSentDto(string OrderId, string EmailAddress);

public sealed record PlaceOrderEventDto(string Type, object Data)
{
    public static PlaceOrderEventDto From(PlaceOrderEvent domainEvent) => domainEvent switch
    {
        OrderPlaced e => new PlaceOrderEventDto("OrderPlaced", new OrderPlacedDto(
            e.Order.OrderId.Value,
            e.Order.AmountToBill.Value,
            e.Order.Lines
                .Select(l => new PricedOrderLineDto(l.OrderLineId.Value, l.ProductCode.Code, l.Quantity.Amount, l.LinePrice.Value))
                .ToList())),
        BillableOrderPlaced e => new PlaceOrderEventDto("BillableOrderPlaced",
            new BillableOrderPlacedDto(e.OrderId.Value, e.AmountToBill.Value)),
        OrderAcknowledgmentSent e => new PlaceOrderEventDto("OrderAcknowledgmentSent",
            new OrderAcknowledgmentSentDto(e.OrderId.Value, e.EmailAddress.Value)),
        null => throw new UnreachableException(),
    };
}

public sealed record PlaceOrderErrorDto(string Code, string Message, string? FieldName)
{
    public static PlaceOrderErrorDto From(PlaceOrderError error) => error switch
    {
        ValidationError e => new PlaceOrderErrorDto("ValidationError", e.Message, e.FieldName),
        PricingError e => new PlaceOrderErrorDto("PricingError", e.Message, null),
        null => throw new UnreachableException(),
    };
}
