using Inventory.Domain.Common;
using Inventory.Domain.ReserveStock;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace OrderTaking.Tests;

// 在庫の引き当て（在庫コンテキスト）と、その結果の反映（注文コンテキスト）のワークフローのテスト。
// 読み込みと保存の依存は関数なので、メモリ上の値を読み、保存された内容をリストに記録して確かめる。
public class StockReservationTests
{
    // ---- 在庫: ReserveStock ----

    private sealed record SavedReservation(IReadOnlyList<StockLevel> Stock, ReserveStockEvent Event);

    private static ReserveStockWorkflow CreateReserveStock(
        List<SavedReservation> saved, params (string Code, decimal Available)[] stock) =>
        ReserveStockImplementation.Create(
            getAvailableStock: code => Task.FromResult(
                StockQuantity.Create("Stock", stock.FirstOrDefault(s => s.Code == code.Value).Available).ValueOrThrow()),
            saveStockReservation: (levels, reserveEvent) =>
            {
                saved.Add(new SavedReservation(levels, reserveEvent));
                return Task.CompletedTask;
            });

    [Fact]
    public async Task 在庫が足りれば引き当て_引き当て後の在庫とイベントを保存する()
    {
        var saved = new List<SavedReservation>();
        var reserveStock = CreateReserveStock(saved, ("W1234", 10m));

        var result = await reserveStock(new ReserveStockCommand("ORDER-1", [new UnvalidatedReservationLine("W1234", 4m)]));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        Assert.IsType<StockReserved>(reserveEvent.Value);
        var level = Assert.Single(Assert.Single(saved).Stock);
        Assert.Equal(("W1234", 6m), (level.ProductCode.Value, level.Quantity.Value));
    }

    [Fact]
    public async Task 同じ製品の数量は合計して判定し_足りなければ1つも引き当てず_イベントだけを保存する()
    {
        var saved = new List<SavedReservation>();
        var reserveStock = CreateReserveStock(saved, ("W1234", 10m), ("G123", 100m));

        var result = await reserveStock(new ReserveStockCommand("ORDER-1",
        [
            new UnvalidatedReservationLine("W1234", 6m),
            new UnvalidatedReservationLine("W1234", 6m),
            new UnvalidatedReservationLine("G123", 1m),
        ]));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        var failed = Assert.IsType<StockReservationFailed>(reserveEvent.Value);
        Assert.Equal(new[] { "W1234" }, failed.ShortProducts.Select(p => p.Value));
        Assert.Empty(Assert.Single(saved).Stock);
    }

    [Fact]
    public async Task 入力が不正なら何も保存しない()
    {
        var saved = new List<SavedReservation>();
        var reserveStock = CreateReserveStock(saved, ("W1234", 10m));

        var result = await reserveStock(new ReserveStockCommand("ORDER-1", [new UnvalidatedReservationLine("X1", 1m)]));

        Assert.IsType<Err<ValidationError>>(result.Value);
        Assert.Empty(saved);
    }

    // ---- 注文: ApplyStockReservation ----

    private sealed record SavedOrder(OrderState Order, ApplyStockReservationEvent Event);

    private static async Task<PricedOrder> CreatePricedOrderAsync()
    {
        // 状態遷移のテストなので、PlaceOrder ワークフローを通して価格計算済みの注文を作る
        var placeOrder = Workflow.Create(
            checkProductCodeExists: _ => true,
            checkAddressExists: address => Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
                new Ok<CheckedAddress>(new CheckedAddress(address.AddressLine1, address.AddressLine2, address.City, address.ZipCode))),
            getProductPrice: _ => Price.Create("Price", 10m).ValueOrThrow(),
            createAcknowledgmentLetter: _ => new HtmlString(""),
            sendAcknowledgment: _ => Task.FromResult<SendResult>(new Sent()),
            savePlacedOrder: (_, _) => Task.CompletedTask);
        var address = new UnvalidatedAddress("千代田1-1", null, "千代田区", "100-0001");
        var order = new UnvalidatedOrder("ORDER-1", new UnvalidatedCustomerInfo("太郎", "山田", "taro@example.com"),
            address, address, [new UnvalidatedOrderLine("LINE-1", "W1234", 2m)]);

        var events = (await placeOrder(order)).ValueOrThrow();
        return Assert.IsType<OrderPlaced>(events[0].Value).Order;
    }

    private static ApplyStockReservationWorkflow CreateApply(OrderState? current, List<SavedOrder> saved) =>
        ApplyStockReservationImplementation.Create(
            findOrder: _ => Task.FromResult(current),
            saveResolvedOrder: (order, applied) =>
            {
                saved.Add(new SavedOrder(order, applied));
                return Task.CompletedTask;
            });

    [Fact]
    public async Task 引き当て待ちの注文は在庫が引き当てられたら確定として保存する()
    {
        var pricedOrder = await CreatePricedOrderAsync();
        OrderState current = new PendingStockOrder(pricedOrder);
        var saved = new List<SavedOrder>();

        var result = await CreateApply(current, saved)(new StockWasReserved(pricedOrder.OrderId));

        var applied = Assert.IsType<Ok<ApplyStockReservationEvent>>(result.Value).Value;
        Assert.IsType<OrderConfirmed>(applied.Value);
        Assert.IsType<ConfirmedOrder>(Assert.Single(saved).Order.Value);
    }

    [Fact]
    public async Task 引き当て待ちの注文は在庫が足りなければ取り消しとして保存する()
    {
        var pricedOrder = await CreatePricedOrderAsync();
        var shortProduct = ProductCode.Create("ProductCode", "W1234").ValueOrThrow();
        OrderState current = new PendingStockOrder(pricedOrder);
        var saved = new List<SavedOrder>();

        var result = await CreateApply(current, saved)(
            new StockWasShort(pricedOrder.OrderId, [shortProduct]));

        var applied = Assert.IsType<Ok<ApplyStockReservationEvent>>(result.Value).Value;
        var cancelled = Assert.IsType<OrderCancelled>(applied.Value);
        Assert.Equal("W1234", Assert.Single(cancelled.Order.ShortProducts).Code);
        Assert.IsType<CancelledOrder>(Assert.Single(saved).Order.Value);
    }

    [Fact]
    public async Task 確定済みの注文には反映せず_何も保存しない()
    {
        var pricedOrder = await CreatePricedOrderAsync();
        OrderState current = new ConfirmedOrder(pricedOrder);
        var saved = new List<SavedOrder>();

        var result = await CreateApply(current, saved)(new StockWasReserved(pricedOrder.OrderId));

        var error = Assert.IsType<Err<ApplyStockReservationError>>(result.Value).Error;
        Assert.IsType<OrderAlreadyResolved>(error.Value);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 注文が見つからなければエラー()
    {
        var pricedOrder = await CreatePricedOrderAsync();

        var result = await CreateApply(null, [])(new StockWasReserved(pricedOrder.OrderId));

        var error = Assert.IsType<Err<ApplyStockReservationError>>(result.Value).Error;
        Assert.IsType<OrderNotFound>(error.Value);
    }
}
