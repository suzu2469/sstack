using System.Diagnostics;
using Ordering.Contracts;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure.PlaceOrder;

// ルール8: ドメイン型 → 公開契約（Contracts）や応答 DTO への変換（常に成功する）。
// Contracts はドメインを参照できないので、変換はここ（Infrastructure）に置く。
internal static class EventMapping
{
    public static OrderingEventDto ToContract(PlaceOrderEvent domainEvent) => domainEvent switch
    {
        OrderPlaced e => new OrderingEventDto("OrderPlaced", new OrderPlacedDto(
            e.Order.OrderId.Value,
            e.Order.AmountToBill.Value,
            e.Order.Lines
                .Select(l => new PricedOrderLineDto(l.OrderLineId.Value, l.ProductCode.Code, l.Quantity.Amount, l.LinePrice.Value))
                .ToList())),
        BillableOrderPlaced e => new OrderingEventDto("BillableOrderPlaced",
            new BillableOrderPlacedDto(e.OrderId.Value, e.AmountToBill.Value)),
        OrderAcknowledgmentSent e => new OrderingEventDto("OrderAcknowledgmentSent",
            new OrderAcknowledgmentSentDto(e.OrderId.Value, e.EmailAddress.Value)),
        null => throw new UnreachableException(),
    };

    public static PlaceOrderErrorDto ToDto(PlaceOrderError error) => error switch
    {
        ValidationError e => new PlaceOrderErrorDto("ValidationError", e.Message, e.FieldName),
        PricingError e => new PlaceOrderErrorDto("PricingError", e.Message, null),
        null => throw new UnreachableException(),
    };
}
