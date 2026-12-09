using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace OrderTaking.Tests;

// テストの名前の後ろは、docs/workflows/place-order.qnt の同じ場合のシナリオ（run）。
public class PlaceOrderTests
{
    private sealed record Saved(PendingStockOrder Order, IReadOnlyList<PlaceOrderEvent> Events);

    // 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる。
    // 保存の依存も関数なので、保存された内容をリストに記録して確かめる。
    private static PlaceOrderWorkflow CreateWorkflow(
        bool productExists = true,
        bool addressExists = true,
        decimal unitPrice = 10m,
        List<Saved>? saved = null,
        SavePlacedOrder? savePlacedOrder = null) =>
        Workflow.Create(
            checkProductCodeExists: _ => productExists,
            checkAddressExists: address => Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
                addressExists
                    ? new Ok<CheckedAddress>(new CheckedAddress(
                        address.AddressLine1, address.AddressLine2, address.City, address.ZipCode))
                    : new Err<AddressValidationError>(new AddressNotFound())),
            getProductPrice: _ => Price.Create("Price", unitPrice).ValueOrThrow(),
            savePlacedOrder: savePlacedOrder ?? ((order, events) =>
            {
                saved?.Add(new Saved(order, events));
                return Task.CompletedTask;
            }));

    private static readonly UnvalidatedAddress Address = new("千代田1-1", null, "千代田区", "100-0001");

    private static UnvalidatedOrder CreateOrder(string email = "taro@example.com", string productCode = "W1234", decimal quantity = 2) =>
        CreateOrderWithLines([new UnvalidatedOrderLine("LINE-1", productCode, quantity)], email);

    private static UnvalidatedOrder CreateOrderWithLines(IReadOnlyList<UnvalidatedOrderLine> lines, string email = "taro@example.com") =>
        new(
            OrderId: "ORDER-001",
            CustomerInfo: new UnvalidatedCustomerInfo("太郎", "山田", email),
            ShippingAddress: Address,
            BillingAddress: Address,
            Lines: lines);

    private static ValidationError ValidationErrorOf(Result<IReadOnlyList<PlaceOrderEvent>, PlaceOrderError> result) =>
        Assert.IsType<ValidationError>(Assert.IsType<Err<PlaceOrderError>>(result.Value).Error.Value);

    [Fact]
    public async Task 正しい注文は引き当て待ちとして保存され_OrderPlacedとBillableOrderPlacedを出す_validOrderIsPlaced()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(saved: saved)(CreateOrder());

        var events = Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value).Value;
        Assert.Equal(2, events.Count);
        Assert.Contains(events, e => e is OrderPlaced);
        Assert.Contains(events, e => e is BillableOrderPlaced);
        var single = Assert.Single(saved); // 確認メールは別のワークフローが送る
        Assert.Equal(events, single.Events);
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
    public async Task メールアドレスが不正なら検証エラーで_何も保存しない()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(saved: saved)(CreateOrder(email: "not-an-email"));

        Assert.Equal("EmailAddress", ValidationErrorOf(result).FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 存在しない製品なら検証エラーで_何も保存しない_unknownProductSavesNothing()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(productExists: false, saved: saved)(CreateOrder());

        Assert.Equal("ProductCode", ValidationErrorOf(result).FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 住所が実在しなければ検証エラー_unknownAddressIsValidationError()
    {
        var result = await CreateWorkflow(addressExists: false)(CreateOrder());

        Assert.Equal("Address", ValidationErrorOf(result).FieldName);
    }

    [Fact]
    public async Task 明細が1つもない注文は検証エラーで_何も保存しない_orderWithoutLinesSavesNothing()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(saved: saved)(CreateOrderWithLines([]));

        Assert.Equal("Lines", ValidationErrorOf(result).FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 明細があるかは住所の検証の後に確かめる()
    {
        // 文書の ValidateOrder の順番: 注文 ID・顧客 → 住所 → 明細が1つ以上あるか → 明細ごとの検証
        var result = await CreateWorkflow(addressExists: false)(CreateOrderWithLines([]));

        Assert.Equal("Address", ValidationErrorOf(result).FieldName);
    }

    [Fact]
    public async Task ウィジェットの数量が小数なら検証エラー()
    {
        var result = await CreateWorkflow()(CreateOrder(productCode: "W1234", quantity: 1.5m));

        Assert.Equal("Quantity", ValidationErrorOf(result).FieldName);
    }

    [Fact]
    public async Task ギズモの重さが0_05kg未満なら検証エラー_gizmoUnderMinimumWeightIsValidationError()
    {
        var result = await CreateWorkflow()(CreateOrder(productCode: "G123", quantity: 0.04m));

        Assert.Equal("Quantity", ValidationErrorOf(result).FieldName);
    }

    [Fact]
    public async Task 明細金額が上限を超えたら価格計算エラーで_何も保存しない_linePriceOverLimitIsPricingError()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(unitPrice: 500m, saved: saved)(CreateOrder(quantity: 3));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        Assert.IsType<PricingError>(error.Value);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 請求額が上限を超えたら価格計算エラー_billingAmountOverLimitIsPricingError()
    {
        // 明細金額 1000 の明細が 11 個で、請求額は 11000（上限は 10000）
        var lines = Enumerable.Range(1, 11).Select(i => new UnvalidatedOrderLine($"LINE-{i}", "W1234", 1m)).ToList();

        var result = await CreateWorkflow(unitPrice: 1000m)(CreateOrderWithLines(lines));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        Assert.IsType<PricingError>(error.Value);
    }

    [Fact]
    public async Task 請求額が0ならBillableOrderPlacedは出さない_zeroAmountOrderHasNoBillableEvent()
    {
        var saved = new List<Saved>();

        var result = await CreateWorkflow(unitPrice: 0m, saved: saved)(CreateOrder());

        var events = Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value).Value;
        Assert.IsType<OrderPlaced>(Assert.Single(events).Value);
        Assert.Single(saved);
    }

    [Fact]
    public async Task 保存に失敗したらインフラの障害として例外で伝わる()
    {
        var workflow = CreateWorkflow(
            savePlacedOrder: (_, _) => Task.FromException(new InvalidOperationException("DB に接続できません")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => workflow(CreateOrder()));
    }
}
