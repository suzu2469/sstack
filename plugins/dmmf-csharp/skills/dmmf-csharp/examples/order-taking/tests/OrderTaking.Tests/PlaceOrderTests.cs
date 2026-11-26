using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace OrderTaking.Tests;

public class PlaceOrderTests
{
    // 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる
    private static PlaceOrderWorkflow CreateWorkflow(bool productExists = true, decimal unitPrice = 10m) =>
        Workflow.Create(
            checkProductCodeExists: _ => productExists,
            checkAddressExists: address => Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
                new Ok<CheckedAddress>(new CheckedAddress(
                    address.AddressLine1, address.AddressLine2, address.City, address.ZipCode))),
            getProductPrice: _ => Price.Create("Price", unitPrice).ValueOrThrow(),
            createAcknowledgmentLetter: _ => new HtmlString("<p>ありがとうございます</p>"),
            sendAcknowledgment: _ => Task.FromResult<SendResult>(new Sent()));

    private static readonly UnvalidatedAddress Address = new("千代田1-1", null, "千代田区", "100-0001");

    private static UnvalidatedOrder CreateOrder(string email = "taro@example.com", string productCode = "W1234", decimal quantity = 2) =>
        new(
            OrderId: "ORDER-001",
            CustomerInfo: new UnvalidatedCustomerInfo("太郎", "山田", email),
            ShippingAddress: Address,
            BillingAddress: Address,
            Lines: [new UnvalidatedOrderLine("LINE-1", productCode, quantity)]);

    [Fact]
    public async Task 正しい注文ならイベントが3つ発行される()
    {
        var result = await CreateWorkflow()(CreateOrder());

        var events = Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value).Value;
        Assert.Equal(3, events.Count);
        Assert.Contains(events, e => e is OrderPlaced);
        Assert.Contains(events, e => e is BillableOrderPlaced);
        Assert.Contains(events, e => e is OrderAcknowledgmentSent);
    }

    [Fact]
    public async Task 請求額は単価と数量から計算される()
    {
        var result = await CreateWorkflow(unitPrice: 10m)(CreateOrder(quantity: 3));

        var events = Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value).Value;
        var placed = Assert.IsType<OrderPlaced>(events[0].Value);
        Assert.Equal(30m, placed.Order.AmountToBill.Value);
    }

    [Fact]
    public async Task メールアドレスが不正なら検証エラー()
    {
        var result = await CreateWorkflow()(CreateOrder(email: "not-an-email"));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        var validationError = Assert.IsType<ValidationError>(error.Value);
        Assert.Equal("EmailAddress", validationError.FieldName);
    }

    [Fact]
    public async Task 存在しない製品なら検証エラー()
    {
        var result = await CreateWorkflow(productExists: false)(CreateOrder());

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        var validationError = Assert.IsType<ValidationError>(error.Value);
        Assert.Equal("ProductCode", validationError.FieldName);
    }

    [Fact]
    public async Task ウィジェットの数量が小数なら検証エラー()
    {
        var result = await CreateWorkflow()(CreateOrder(productCode: "W1234", quantity: 1.5m));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        var validationError = Assert.IsType<ValidationError>(error.Value);
        Assert.Equal("Quantity", validationError.FieldName);
    }

    [Fact]
    public async Task 明細金額が上限を超えたら価格計算エラー()
    {
        var result = await CreateWorkflow(unitPrice: 500m)(CreateOrder(quantity: 3));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        Assert.IsType<PricingError>(error.Value);
    }
}
