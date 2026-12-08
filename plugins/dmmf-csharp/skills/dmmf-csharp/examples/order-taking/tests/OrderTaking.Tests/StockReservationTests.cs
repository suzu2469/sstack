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
    // テストの名前の後ろは、docs/workflows/reserve-stock.qnt の同じ場合のシナリオ（run）。
    // 在庫は reserve-stock.qnt の INITIAL_STOCK と同じ形（ウィジェット 10 個と 5 個、ギズモ 100 kg）

    private sealed record SavedReservation(IReadOnlyList<StockLevel> Stock, ReserveStockEvent Event);

    private static readonly (string Code, decimal Available)[] InitialStock = [("W1234", 10m), ("W5678", 5m), ("G123", 100m)];

    /// <summary>在庫に記録のない製品は、在庫数 0 として読む</summary>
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

    private static async Task<(Result<ReserveStockEvent, ValidationError> Result, List<SavedReservation> Saved)> ReserveAsync(
        string? orderId, params UnvalidatedReservationLine[] lines)
    {
        var saved = new List<SavedReservation>();
        var result = await CreateReserveStock(saved, InitialStock)(new ReserveStockCommand(orderId, lines));
        return (result, saved);
    }

    private static UnvalidatedReservationLine Line(string code, decimal quantity) => new(code, quantity);

    [Fact]
    public async Task 在庫が足りれば引き当て_引き当て後の在庫とイベントを保存する_enoughStockIsReserved()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("W1234", 4m));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        var reserved = Assert.IsType<StockReserved>(reserveEvent.Value);
        Assert.Equal(("W1234", 4m), (Assert.Single(reserved.Lines).ProductCode.Value, reserved.Lines[0].Quantity.Value));
        var single = Assert.Single(saved);
        var level = Assert.Single(single.Stock); // 引き当てた製品の在庫数だけを書き込む
        Assert.Equal(("W1234", 6m), (level.ProductCode.Value, level.Quantity.Value));
        Assert.IsType<StockReserved>(single.Event.Value);
    }

    [Fact]
    public async Task ギズモは0_05kgのような小数の重さも引き当てる()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("G123", 0.05m));

        Assert.IsType<StockReserved>(Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value.Value);
        Assert.Equal(99.95m, Assert.Single(Assert.Single(saved).Stock).Quantity.Value);
    }

    [Fact]
    public async Task 同じ製品の数量は合計して判定し_足りなければ1つも引き当てず_イベントだけを保存する_summedShortageReservesNothing()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("W1234", 6m), Line("W1234", 6m), Line("G123", 1m));

        var reserveEvent = Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value;
        var failed = Assert.IsType<StockReservationFailed>(reserveEvent.Value);
        Assert.Equal(new[] { "W1234" }, failed.ShortProducts.Select(p => p.Value));
        Assert.Empty(Assert.Single(saved).Stock);
    }

    [Fact]
    public async Task 在庫に記録のない製品は在庫数0として読むので足りなかったになる_unrecordedProductIsShort()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("W9999", 1m));

        var failed = Assert.IsType<StockReservationFailed>(Assert.IsType<Ok<ReserveStockEvent>>(result.Value).Value.Value);
        Assert.Equal(new[] { "W9999" }, failed.ShortProducts.Select(p => p.Value));
        Assert.Empty(Assert.Single(saved).Stock);
    }

    [Fact]
    public async Task 製品コードの形式が正しくなければ検証エラーで_何も保存しない_malformedProductCodeSavesNothing()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("X1", 1m));

        Assert.Equal("ProductCode", Assert.IsType<Err<ValidationError>>(result.Value).Error.FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 明細が1つもなければ検証エラーで_何も保存しない_emptyCommandSavesNothing()
    {
        var (result, saved) = await ReserveAsync("ORDER-1");

        Assert.Equal("Lines", Assert.IsType<Err<ValidationError>>(result.Value).Error.FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 数量が0の明細があれば検証エラーで_ほかの明細も引き当てない_zeroQuantityLineSavesNothing()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("W1234", 4m), Line("G123", 0m));

        Assert.Equal("Quantity", Assert.IsType<Err<ValidationError>>(result.Value).Error.FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 数量が1000000を超えたら検証エラーで_何も保存しない_quantityOverLimitSavesNothing()
    {
        var (result, saved) = await ReserveAsync("ORDER-1", Line("W1234", 1_000_001m));

        Assert.Equal("Quantity", Assert.IsType<Err<ValidationError>>(result.Value).Error.FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task ギズモの上限はkgで1000000_それを超えなければ在庫と比べて判断する_gizmoLimitIsInKilograms()
    {
        var (atLimit, _) = await ReserveAsync("ORDER-1", Line("G123", 1_000_000m));
        var (overLimit, saved) = await ReserveAsync("ORDER-2", Line("G123", 1_000_000.01m));

        Assert.IsType<StockReservationFailed>(Assert.IsType<Ok<ReserveStockEvent>>(atLimit.Value).Value.Value);
        Assert.Equal("Quantity", Assert.IsType<Err<ValidationError>>(overLimit.Value).Error.FieldName);
        Assert.Empty(saved);
    }

    [Fact]
    public async Task 注文IDの形式が正しくなければ検証エラー_malformedOrderIdIsValidationError()
    {
        var (result, saved) = await ReserveAsync(null, Line("W1234", 1m));

        Assert.Equal("OrderId", Assert.IsType<Err<ValidationError>>(result.Value).Error.FieldName);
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
