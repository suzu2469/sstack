using Inventory.Domain.Common;
using Inventory.Domain.ReserveStock;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace OrderTaking.Tests;

// 在庫の引き当て（在庫コンテキスト）と、その結果の反映（注文コンテキスト）のワークフローのテスト
public class StockReservationTests
{
    // ---- 在庫: ReserveStock ----

    private static ReserveStockWorkflow CreateReserveStock(params (string Code, decimal Available)[] stock) =>
        ReserveStockImplementation.Create(getAvailableStock: code =>
            StockQuantity.Create("Stock", stock.FirstOrDefault(s => s.Code == code.Value).Available).ValueOrThrow());

    [Fact]
    public void 在庫が足りれば引き当てる()
    {
        var reserveStock = CreateReserveStock(("W1234", 10m));

        var result = reserveStock(new ReserveStockCommand("ORDER-1", [new UnvalidatedReservationLine("W1234", 10m)]));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        Assert.IsType<StockReserved>(reserveEvent.Value);
    }

    [Fact]
    public void 同じ製品の数量は合計して判定し_足りなければ1つも引き当てない()
    {
        var reserveStock = CreateReserveStock(("W1234", 10m), ("G123", 100m));

        var result = reserveStock(new ReserveStockCommand("ORDER-1",
        [
            new UnvalidatedReservationLine("W1234", 6m),
            new UnvalidatedReservationLine("W1234", 6m),
            new UnvalidatedReservationLine("G123", 1m),
        ]));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        var failed = Assert.IsType<StockReservationFailed>(reserveEvent.Value);
        Assert.Equal(new[] { "W1234" }, failed.ShortProducts.Select(p => p.Value));
    }

    // ---- 注文: ApplyStockReservation ----

    private static async Task<PricedOrder> CreatePricedOrderAsync()
    {
        // 状態遷移のテストなので、PlaceOrder ワークフローを通して価格計算済みの注文を作る
        var placeOrder = Workflow.Create(
            checkProductCodeExists: _ => true,
            checkAddressExists: address => Task.FromResult<Result<CheckedAddress, AddressValidationError>>(
                new Ok<CheckedAddress>(new CheckedAddress(address.AddressLine1, address.AddressLine2, address.City, address.ZipCode))),
            getProductPrice: _ => Price.Create("Price", 10m).ValueOrThrow(),
            createAcknowledgmentLetter: _ => new HtmlString(""),
            sendAcknowledgment: _ => Task.FromResult<SendResult>(new Sent()));
        var address = new UnvalidatedAddress("千代田1-1", null, "千代田区", "100-0001");
        var order = new UnvalidatedOrder("ORDER-1", new UnvalidatedCustomerInfo("太郎", "山田", "taro@example.com"),
            address, address, [new UnvalidatedOrderLine("LINE-1", "W1234", 2m)]);

        var events = (await placeOrder(order)).ValueOrThrow();
        return Assert.IsType<OrderPlaced>(events[0].Value).Order;
    }

    private static readonly ApplyStockReservationWorkflow Apply = ApplyStockReservationImplementation.Create();

    [Fact]
    public async Task 引き当て待ちの注文は在庫が引き当てられたら確定する()
    {
        var pricedOrder = await CreatePricedOrderAsync();

        var result = Apply(new ApplyStockReservationCommand(
            new PendingStockOrder(pricedOrder), new StockWasReserved(pricedOrder.OrderId)));

        var applied = Assert.IsType<Ok<ApplyStockReservationEvent>>(result.Value).Value;
        Assert.IsType<OrderConfirmed>(applied.Value);
    }

    [Fact]
    public async Task 引き当て待ちの注文は在庫が足りなければ取り消す()
    {
        var pricedOrder = await CreatePricedOrderAsync();
        var shortProduct = ProductCode.Create("ProductCode", "W1234").ValueOrThrow();

        var result = Apply(new ApplyStockReservationCommand(
            new PendingStockOrder(pricedOrder), new StockWasShort(pricedOrder.OrderId, [shortProduct])));

        var applied = Assert.IsType<Ok<ApplyStockReservationEvent>>(result.Value).Value;
        var cancelled = Assert.IsType<OrderCancelled>(applied.Value);
        Assert.Equal("W1234", Assert.Single(cancelled.Order.ShortProducts).Code);
    }

    [Fact]
    public async Task 確定済みの注文には反映しない()
    {
        var pricedOrder = await CreatePricedOrderAsync();

        var result = Apply(new ApplyStockReservationCommand(
            new ConfirmedOrder(pricedOrder), new StockWasReserved(pricedOrder.OrderId)));

        Assert.IsType<Err<OrderAlreadyResolved>>(result.Value);
    }
}
