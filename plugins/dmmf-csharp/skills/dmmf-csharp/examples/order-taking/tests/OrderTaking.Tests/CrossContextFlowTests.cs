using Catalog.Infrastructure;
using Inventory.Infrastructure;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure;
using SharedKernel;

namespace OrderTaking.Tests;

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の DI の登録を使い、アウトボックスの配信だけをテストから手で進める。
public sealed class CrossContextFlowTests : IDisposable
{
    private readonly ServiceProvider provider;

    public CrossContextFlowTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMessaging();
        services.AddCatalog();
        services.AddOrdering();
        services.AddInventory();
        provider = services.BuildServiceProvider();
    }

    public void Dispose() => provider.Dispose();

    private OrderingDatabase Orders => provider.GetRequiredService<OrderingDatabase>();
    private InventoryDatabase Stock => provider.GetRequiredService<InventoryDatabase>();

    private async Task PlaceOrderAsync(string orderId, string productCode, decimal quantity)
    {
        using var scope = provider.CreateScope();
        var address = new UnvalidatedAddress("千代田1-1", null, "千代田区", "100-0001");
        var order = new UnvalidatedOrder(orderId, new UnvalidatedCustomerInfo("太郎", "山田", "taro@example.com"),
            address, address, [new UnvalidatedOrderLine("LINE-1", productCode, quantity)]);

        var result = await scope.ServiceProvider.GetRequiredService<PlaceOrderWorkflow>()(order);
        Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value);
    }

    // 新しいイベントがなくなるまで配信する（本番では OutboxRelayService が定期的に行う）
    private async Task DispatchAllAsync()
    {
        var relay = provider.GetRequiredService<OutboxRelay>();
        while (await relay.DispatchPendingAsync() > 0) { }
    }

    private OrderState OrderOf(string orderId)
    {
        Assert.True(Orders.TryFindOrder(orderId, out var order));
        return order;
    }

    [Fact]
    public async Task 注文した直後は引き当て待ちで_在庫が引き当てられると確定する()
    {
        await PlaceOrderAsync("ORDER-1", "W1234", 3m);
        Assert.IsType<PendingStockOrder>(OrderOf("ORDER-1").Value);

        await DispatchAllAsync();

        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-1").Value);
        Assert.Equal(97m, Stock.AvailableOf("W1234"));
    }

    [Fact]
    public async Task 在庫が足りなければ注文は取り消され_在庫は減らない()
    {
        await PlaceOrderAsync("ORDER-2", "W5678", 10m); // 在庫は 5

        await DispatchAllAsync();

        var cancelled = Assert.IsType<CancelledOrder>(OrderOf("ORDER-2").Value);
        Assert.Equal("W5678", Assert.Single(cancelled.ShortProducts).Code);
        Assert.Equal(5m, Stock.AvailableOf("W5678"));
    }

    [Fact]
    public async Task 同じイベントが2回届いても在庫は1回しか減らない()
    {
        await PlaceOrderAsync("ORDER-3", "W1234", 3m);
        var orderPlaced = Orders.GetPending().First(m => m.Payload is Ordering.Contracts.OrderPlacedDto);

        await DispatchAllAsync();

        // 同じメッセージをもう一度配信する（少なくとも1回の配信では起こりうる）
        using var scope = provider.CreateScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IMessageHandler>().Where(h => h.CanHandle(orderPlaced.Payload)))
            await handler.HandleAsync(orderPlaced);
        await DispatchAllAsync();

        Assert.Equal(97m, Stock.AvailableOf("W1234"));
        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-3").Value);
    }

    [Fact]
    public async Task 配信済みにする前に落ちても_もう一度配信され_在庫は1回しか減らない()
    {
        await PlaceOrderAsync("ORDER-4", "W1234", 1m);
        var orderPlaced = Orders.GetPending().First(m => m.Payload is Ordering.Contracts.OrderPlacedDto);

        // 在庫側の処理は終わったが、配信済みにする前にプロセスが落ちた
        using (var scope = provider.CreateScope())
        {
            var handler = scope.ServiceProvider.GetServices<IMessageHandler>().Single(h => h.CanHandle(orderPlaced.Payload));
            await Assert.ThrowsAsync<InvalidOperationException>(() => FailAfter(handler.HandleAsync(orderPlaced)));
        }
        Assert.IsType<PendingStockOrder>(OrderOf("ORDER-4").Value);

        await DispatchAllAsync(); // 配信済みになっていないので OrderPlaced がもう一度届くが、処理済みなので何もしない

        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-4").Value);
        Assert.Equal(99m, Stock.AvailableOf("W1234"));
    }

    [Fact]
    public async Task 確認メールはコミットの後にOrderPlacedを受けて1回だけ送られる()
    {
        await PlaceOrderAsync("ORDER-6", "W1234", 1m);
        Assert.False(Orders.IsAcknowledged("ORDER-6")); // 注文の受付ではまだ送らない
        var orderPlaced = Orders.GetPending().First(m => m.Payload is Ordering.Contracts.OrderPlacedDto);

        await DispatchAllAsync();
        Assert.True(Orders.IsAcknowledged("ORDER-6"));

        // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
        //（送っていれば、送ったことを知らせる OrderAcknowledgmentSentDto がアウトボックスに増える）
        using (var scope = provider.CreateScope())
        {
            foreach (var handler in scope.ServiceProvider.GetServices<IMessageHandler>().Where(h => h.CanHandle(orderPlaced.Payload)))
                await handler.HandleAsync(orderPlaced);
        }

        Assert.DoesNotContain(Orders.GetPending(), m => m.Payload is Ordering.Contracts.OrderAcknowledgmentSentDto);
    }

    // ハンドラーは成功したが、その後で配信が失敗した場合（配信済みの記録の前に落ちた）を再現する
    private static async Task FailAfter(Task handling)
    {
        await handling;
        throw new InvalidOperationException("配信済みにする前にプロセスが落ちた");
    }
}
