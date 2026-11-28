using System.Diagnostics;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.PlaceOrder;

// ルール5: ワークフローは小さな関数のパイプライン
// Validate → Price → CreateEvents → Save → Acknowledge（読み込み → 判断 → 保存 → 確認メール）
// 保存まで終えてから値を返すので、呼び出し側が保存を忘れることはない（ルール7）。
public static class Workflow
{
    public static PlaceOrderWorkflow Create(
        CheckProductCodeExists checkProductCodeExists,
        CheckAddressExists checkAddressExists,
        GetProductPrice getProductPrice,
        CreateOrderAcknowledgmentLetter createAcknowledgmentLetter,
        SendOrderAcknowledgment sendAcknowledgment,
        SavePlacedOrder savePlacedOrder) =>
        async unvalidatedOrder =>
        {
            var validated = (await ValidateOrder(checkProductCodeExists, checkAddressExists, unvalidatedOrder))
                .MapError(e => (PlaceOrderError)e);

            var priced = validated
                .Bind(order => PriceOrder(getProductPrice, order).MapError(e => (PlaceOrderError)e));

            return await priced.MapAsync(async order =>
            {
                // 業務ルール: 受け付けた注文は、在庫の引き当てを待つ状態から始まる（ルール15）
                var events = CreateEvents(order);
                await savePlacedOrder(new PendingStockOrder(order), events);

                // 確認メールはトランザクションに入れられない外部への副作用なので、保存が成功してから送る。
                // 送れたかどうかは呼び出し元に返すだけで、他のコンテキストには知らせない（アウトボックスに記録しない）
                var acknowledgment = await AcknowledgeOrder(createAcknowledgmentLetter, sendAcknowledgment, order);
                return WithAcknowledgment(events, acknowledgment);
            });
        };

    // ---------------------------------------------------------------
    // ステップ1: 検証
    // ---------------------------------------------------------------

    internal static async Task<Result<ValidatedOrder, ValidationError>> ValidateOrder(
        CheckProductCodeExists checkProductCodeExists,
        CheckAddressExists checkAddressExists,
        UnvalidatedOrder order)
    {
        // C# のクエリ式の中では await できないので、非同期の部分だけ先に実行する
        var shippingAddress = await ToAddress(checkAddressExists, order.ShippingAddress);
        var billingAddress = await ToAddress(checkAddressExists, order.BillingAddress);

        return
            from orderId in OrderId.Create("OrderId", order.OrderId)
            from customerInfo in ToCustomerInfo(order.CustomerInfo)
            from shipping in shippingAddress
            from billing in billingAddress
            from lines in order.Lines.Traverse(line => ToValidatedOrderLine(checkProductCodeExists, line))
            select new ValidatedOrder(orderId, customerInfo, shipping, billing, lines);
    }

    private static Result<CustomerInfo, ValidationError> ToCustomerInfo(UnvalidatedCustomerInfo info) =>
        from firstName in String50.Create("FirstName", info.FirstName)
        from lastName in String50.Create("LastName", info.LastName)
        from email in EmailAddress.Create("EmailAddress", info.EmailAddress)
        select new CustomerInfo(new PersonalName(firstName, lastName), email);

    private static async Task<Result<Address, ValidationError>> ToAddress(
        CheckAddressExists checkAddressExists, UnvalidatedAddress address)
    {
        var checkedAddress = await checkAddressExists(address);
        return checkedAddress
            .MapError(e => ToValidationError(e))
            .Bind(a => ToValidAddress(a));
    }

    private static Result<Address, ValidationError> ToValidAddress(CheckedAddress address) =>
        from line1 in String50.Create("AddressLine1", address.AddressLine1)
        from line2 in String50.CreateOptional("AddressLine2", address.AddressLine2)
        from city in String50.Create("City", address.City)
        from zipCode in ZipCode.Create("ZipCode", address.ZipCode)
        select new Address(line1, line2, city, zipCode);

    private static ValidationError ToValidationError(AddressValidationError error) => error switch
    {
        AddressInvalidFormat => new ValidationError("Address", "住所の形式が正しくありません"),
        AddressNotFound => new ValidationError("Address", "住所が見つかりません"),
        null => throw new UnreachableException(),
    };

    private static Result<ValidatedOrderLine, ValidationError> ToValidatedOrderLine(
        CheckProductCodeExists checkProductCodeExists, UnvalidatedOrderLine line) =>
        from orderLineId in OrderLineId.Create("OrderLineId", line.OrderLineId)
        from productCode in ToProductCode(checkProductCodeExists, line.ProductCode)
        from quantity in OrderQuantity.Create("Quantity", productCode, line.Quantity)
        select new ValidatedOrderLine(orderLineId, productCode, quantity);

    private static Result<ProductCode, ValidationError> ToProductCode(
        CheckProductCodeExists checkProductCodeExists, string? code) =>
        ProductCode.Create("ProductCode", code)
            .Bind(productCode => EnsureProductExists(checkProductCodeExists, productCode));

    private static Result<ProductCode, ValidationError> EnsureProductExists(
        CheckProductCodeExists checkProductCodeExists, ProductCode productCode) =>
        checkProductCodeExists(productCode)
            ? new Ok<ProductCode>(productCode)
            : new Err<ValidationError>(new ValidationError("ProductCode", $"存在しない製品です: {productCode.Code}"));

    // ---------------------------------------------------------------
    // ステップ2: 価格計算（純粋関数）
    // ---------------------------------------------------------------

    internal static Result<PricedOrder, PricingError> PriceOrder(GetProductPrice getProductPrice, ValidatedOrder order) =>
        from lines in order.Lines.Traverse(line => PriceOrderLine(getProductPrice, line))
        from amountToBill in BillingAmount.SumPrices(lines.Select(l => l.LinePrice)).MapError(e => ToPricingError(e))
        select new PricedOrder(
            order.OrderId,
            order.CustomerInfo,
            order.ShippingAddress,
            order.BillingAddress,
            amountToBill,
            lines);

    private static Result<PricedOrderLine, PricingError> PriceOrderLine(
        GetProductPrice getProductPrice, ValidatedOrderLine line) =>
        from linePrice in getProductPrice(line.ProductCode).Multiply(line.Quantity.Amount).MapError(e => ToPricingError(e))
        select new PricedOrderLine(line.OrderLineId, line.ProductCode, line.Quantity, linePrice);

    private static PricingError ToPricingError(ValidationError error) =>
        new($"{error.FieldName}: {error.Message}");

    // ---------------------------------------------------------------
    // ステップ3: 確認メールの送信（I/O は依存として渡された関数経由）
    // ---------------------------------------------------------------

    private static async Task<OrderAcknowledgmentSent?> AcknowledgeOrder(
        CreateOrderAcknowledgmentLetter createLetter,
        SendOrderAcknowledgment sendAcknowledgment,
        PricedOrder order)
    {
        var acknowledgment = new OrderAcknowledgment(order.CustomerInfo.EmailAddress, createLetter(order));
        var result = await sendAcknowledgment(acknowledgment);
        return result switch
        {
            Sent => new OrderAcknowledgmentSent(order.OrderId, order.CustomerInfo.EmailAddress),
            NotSent => null, // 送信失敗は注文全体の失敗にはしない
            null => throw new UnreachableException(),
        };
    }

    // ---------------------------------------------------------------
    // ステップ4: イベントの作成（純粋関数）
    // ---------------------------------------------------------------

    /// <summary>保存と一緒に記録する（他のコンテキストに知らせる）イベントを作る</summary>
    private static IReadOnlyList<PlaceOrderEvent> CreateEvents(PricedOrder order)
    {
        var events = new List<PlaceOrderEvent> { new OrderPlaced(order) };

        if (order.AmountToBill.Value > 0)
            events.Add(new BillableOrderPlaced(order.OrderId, order.BillingAddress, order.AmountToBill));

        return events;
    }

    private static IReadOnlyList<PlaceOrderEvent> WithAcknowledgment(
        IReadOnlyList<PlaceOrderEvent> events, OrderAcknowledgmentSent? acknowledgment)
    {
        var all = new List<PlaceOrderEvent>(events);

        if (acknowledgment is not null)
            all.Add(acknowledgment);

        return all;
    }
}
