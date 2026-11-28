using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace OrderTaking.Tests;

public class PlaceOrderTests
{
    private sealed record Saved(PendingStockOrder Order, IReadOnlyList<PlaceOrderEvent> Events);

    // 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる。
    // 保存の依存も関数なので、保存された内容をリストに記録して確かめる。
    private static PlaceOrderWorkflow CreateWorkflow(
        bool productExists = true,
        decimal unitPrice = 10m,
        List<Saved>? saved = null,
        List<string>? sent = null,
        SavePlacedOrder? savePlacedOrder = null) =>
        Workflow.Create(
            checkProductCodeExists: _ => productExists,
            checkAddressExists: address => Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
                new Ok<CheckedAddress>(new CheckedAddress(
                    address.AddressLine1, address.AddressLine2, address.City, address.ZipCode))),
            getProductPrice: _ => Price.Create("Price", unitPrice).ValueOrThrow(),
            createAcknowledgmentLetter: _ => new HtmlString("<p>ありがとうございます</p>"),
            sendAcknowledgment: acknowledgment =>
            {
                sent?.Add(acknowledgment.EmailAddress.Value);
                return Task.FromResult<SendResult>(new Sent());
            },
            savePlacedOrder: savePlacedOrder ?? ((order, events) =>
            {
                saved?.Add(new Saved(order, events));
                return Task.CompletedTask;
            }));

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

    [Fact]
    public async Task 受け付けた注文は引き当て待ちとして_他に知らせるイベントと一緒に保存される()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(saved: saved)(CreateOrder());

        Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value);
        var single = Assert.Single(saved);
        // 確認メールの送信は保存の後なので、保存するイベントには含まれない
        Assert.Equal(2, single.Events.Count);
        Assert.DoesNotContain(single.Events, e => e is OrderAcknowledgmentSent);
    }

    [Fact]
    public async Task 検証エラーなら何も保存せず_確認メールも送らない()
    {
        var saved = new List<Saved>();
        var sent = new List<string>();

        await CreateWorkflow(saved: saved, sent: sent)(CreateOrder(email: "not-an-email"));

        Assert.Empty(saved);
        Assert.Empty(sent);
    }

    [Fact]
    public async Task 保存に失敗したら確認メールを送らない()
    {
        var sent = new List<string>();
        var workflow = CreateWorkflow(
            sent: sent,
            savePlacedOrder: (_, _) => Task.FromException(new InvalidOperationException("DB に接続できません")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => workflow(CreateOrder()));
        Assert.Empty(sent);
    }
}
