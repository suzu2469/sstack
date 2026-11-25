using Ordering.Domain.PlaceOrder;

namespace Ordering.Infrastructure.PlaceOrder;

// ルール8: HTTP の入力 DTO → 未検証のドメイン型（常に成功する変換。検証はドメインで行う）
// HTTP の入力は注文コンテキストの中だけで使うので、Contracts ではなくここに置く。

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

/// <summary>エラーの応答（HTTP の出力。注文コンテキストの中だけで使う）</summary>
public sealed record PlaceOrderErrorDto(string Code, string Message, string? FieldName);
