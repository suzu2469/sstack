using Catalog.Infrastructure;
using Inventory.Infrastructure;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Contracts;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure;
using Ordering.Infrastructure.AcknowledgeOrder;
using SharedKernel;

namespace OrderTaking.Tests;

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の DI の登録を使い、アウトボックスの配信だけをテストから手で進める。
// メール送信サービス（外の世界）だけは、受け付けるかどうかをテストから決められるものに差し替える。
// テストの名前の後ろの括弧は、docs/workflows/event-flow.qnt の同じ場合のシナリオ（run）。
public sealed class CrossContextFlowTests : IDisposable
{
    private readonly ServiceProvider provider;
    private readonly MailServiceStub mail = new();

    public CrossContextFlowTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMessaging();
        services.AddCatalog();
        services.AddOrdering();
        services.AddInventory();
        services.AddSingleton<IMailServiceClient>(mail); // 後から登録したものが使われる
        provider = services.BuildServiceProvider();
    }

    public void Dispose() => provider.Dispose();

    private OrderingDatabase Orders => provider.GetRequiredService<OrderingDatabase>();
    private InventoryDatabase Stock => provider.GetRequiredService<InventoryDatabase>();
    private OutboxRelay Relay => provider.GetRequiredService<OutboxRelay>();

    private static UnvalidatedOrder CreateOrder(string orderId, params UnvalidatedOrderLine[] lines)
    {
        var address = new UnvalidatedAddress("千代田1-1", null, "千代田区", "100-0001");
        return new UnvalidatedOrder(orderId, new UnvalidatedCustomerInfo("太郎", "山田", "taro@example.com"),
            address, address, lines);
    }

    private async Task<Result<IReadOnlyList<PlaceOrderEvent>, PlaceOrderError>> RunPlaceOrderAsync(UnvalidatedOrder order)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlaceOrderWorkflow>()(order);
    }

    private async Task PlaceOrderAsync(string orderId, string productCode, decimal quantity)
    {
        var result = await RunPlaceOrderAsync(CreateOrder(orderId, new UnvalidatedOrderLine("LINE-1", productCode, quantity)));
        Assert.IsType<Ok<IReadOnlyList<PlaceOrderEvent>>>(result.Value);
    }

    // 配信済みにしたものがなくなるまで配信する（本番では OutboxRelayService が定期的に行う）。
    // 「あとで送り直す」と答えたメッセージは数に入らないので、それだけが残れば止まる（止まらなければテストを失敗させる）
    private async Task DispatchAllAsync()
    {
        for (var run = 0; run < 20; run++)
        {
            if (await Relay.DispatchPendingAsync() == 0) return;
        }
        Assert.Fail("配信が止まりません（送り直しを待つメッセージを、配信済みとして数えている）");
    }

    private OrderState OrderOf(string orderId)
    {
        Assert.True(Orders.TryFindOrder(orderId, out var order));
        return order;
    }

    private OutboxMessage OrderPlacedOf(string orderId) =>
        Orders.GetPending().First(m => m.Payload is OrderPlacedDto placed && placed.OrderId == orderId);

    private bool IsPending<TPayload>(Func<TPayload, bool> condition) =>
        Orders.GetPending().Any(m => m.Payload is TPayload payload && condition(payload));

    private int AcknowledgmentEventsOf(string orderId) =>
        Orders.GetPending().Count(m => m.Payload is OrderAcknowledgmentSentDto sent && sent.OrderId == orderId);

    [Fact]
    public async Task 注文した直後は引き当て待ちで_在庫が引き当てられると確定し_確認メールを1回送る_orderIsReservedConfirmedAndAcknowledged()
    {
        await PlaceOrderAsync("ORDER-1", "W1234", 3m);
        Assert.IsType<PendingStockOrder>(OrderOf("ORDER-1").Value);

        await DispatchAllAsync();

        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-1").Value);
        Assert.Equal(97m, Stock.AvailableOf("W1234"));
        Assert.Equal(1, mail.SentTo("ORDER-1"));
        Assert.True(Orders.IsAcknowledged("ORDER-1"));
        Assert.Empty(Orders.GetPending()); // メッセージはどれも配信済み
        Assert.Empty(Stock.GetPending());
    }

    [Fact]
    public async Task 在庫が足りなければ注文は取り消され_在庫は減らない_shortStockCancelsOrderAndKeepsStock()
    {
        await PlaceOrderAsync("ORDER-2", "W5678", 10m); // 在庫は 5

        await DispatchAllAsync();

        var cancelled = Assert.IsType<CancelledOrder>(OrderOf("ORDER-2").Value);
        Assert.Equal("W5678", Assert.Single(cancelled.ShortProducts).Code);
        Assert.Equal(5m, Stock.AvailableOf("W5678"));
    }

    [Fact]
    public async Task 取り消した注文にも確認メールを送る_cancelledOrderStillGetsMail()
    {
        await PlaceOrderAsync("ORDER-8", "W5678", 10m); // 在庫は 5 なので取り消される

        await DispatchAllAsync();

        Assert.IsType<CancelledOrder>(OrderOf("ORDER-8").Value);
        Assert.Equal(1, mail.SentTo("ORDER-8"));
        Assert.True(Orders.IsAcknowledged("ORDER-8"));
    }

    [Fact]
    public async Task 明細のない注文は受け付けないので_OrderPlacedは出ず在庫の引き当てにも届かない_emptyOrderIsNotPlaced()
    {
        var result = await RunPlaceOrderAsync(CreateOrder("ORDER-9"));

        var error = Assert.IsType<Err<PlaceOrderError>>(result.Value).Error;
        Assert.Equal("Lines", Assert.IsType<ValidationError>(error.Value).FieldName);
        Assert.False(Orders.TryFindOrder("ORDER-9", out _));
        Assert.Empty(Orders.GetPending());

        await DispatchAllAsync();
        Assert.Empty(Stock.GetPending());
        Assert.Equal(0, mail.SentTo("ORDER-9"));
    }

    [Fact]
    public async Task 同じイベントが2回届いても在庫は1回しか減らない_duplicateOrderPlacedReducesStockOnce()
    {
        await PlaceOrderAsync("ORDER-3", "W1234", 3m);
        var orderPlaced = OrderPlacedOf("ORDER-3");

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
    public async Task 配信済みにする前に落ちても_もう一度配信され_在庫は1回しか減らない_duplicateOrderPlacedReducesStockOnce()
    {
        await PlaceOrderAsync("ORDER-4", "W1234", 1m);
        var orderPlaced = OrderPlacedOf("ORDER-4");

        // 在庫側の処理は終わったが、配信済みにする前にプロセスが落ちた。
        // OrderPlaced を受け取るハンドラーは在庫と確認メールの2つあるので、在庫のハンドラーを選ぶ
        using (var scope = provider.CreateScope())
        {
            var handler = scope.ServiceProvider.GetServices<IMessageHandler>()
                .Single(h => h.CanHandle(orderPlaced.Payload) && h.GetType().Assembly == typeof(InventoryModule).Assembly);
            await Assert.ThrowsAsync<InvalidOperationException>(() => FailAfter(handler.HandleAsync(orderPlaced)));
        }
        Assert.IsType<PendingStockOrder>(OrderOf("ORDER-4").Value);
        Assert.Equal(99m, Stock.AvailableOf("W1234"));

        await DispatchAllAsync(); // 配信済みになっていないので OrderPlaced がもう一度届くが、在庫は処理済みなので何もしない

        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-4").Value);
        Assert.Equal(99m, Stock.AvailableOf("W1234"));
    }

    [Fact]
    public async Task 同じOrderPlacedがもう一度届いても_確認メールの2回目は送らない_redeliveredOrderPlacedSendsNoSecondMail()
    {
        await PlaceOrderAsync("ORDER-6", "W1234", 1m);
        Assert.False(Orders.IsAcknowledged("ORDER-6")); // 注文の受付ではまだ送らない
        var orderPlaced = OrderPlacedOf("ORDER-6");

        await DispatchAllAsync();
        Assert.True(Orders.IsAcknowledged("ORDER-6"));

        // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
        //（送っていれば、送ったことを知らせる OrderAcknowledgmentSentDto がアウトボックスに増える）
        using (var scope = provider.CreateScope())
        {
            foreach (var handler in scope.ServiceProvider.GetServices<IMessageHandler>().Where(h => h.CanHandle(orderPlaced.Payload)))
                await handler.HandleAsync(orderPlaced);
        }

        Assert.Equal(1, mail.SentTo("ORDER-6"));
        Assert.Equal(0, AcknowledgmentEventsOf("ORDER-6"));
    }

    [Fact]
    public async Task 送信サービスが受け付けなければ何も記録せず_OrderPlacedは配信済みにならず_次の配信で送り直して1回だけ記録する_refusedMailIsRetriedUntilSent()
    {
        await PlaceOrderAsync("ORDER-7", "W1234", 1m);
        mail.Accepts = false;

        // 1回目の配信: 確認メールのハンドラーは「あとで送り直す」と答え、在庫は引き当てる
        await Relay.DispatchPendingAsync();

        Assert.Equal(1, mail.RefusedTo("ORDER-7"));
        Assert.Equal(0, mail.SentTo("ORDER-7"));
        Assert.False(Orders.IsAcknowledged("ORDER-7"));                       // 送ったことは記録しない
        Assert.Equal(0, AcknowledgmentEventsOf("ORDER-7"));                  // OrderAcknowledgmentSent も出さない
        Assert.True(IsPending<OrderPlacedDto>(e => e.OrderId == "ORDER-7"));  // OrderPlaced は配信済みにならない
        Assert.False(IsPending<BillableOrderPlacedDto>(e => e.OrderId == "ORDER-7")); // 後ろのメッセージは同じ回に配信済みになる
        Assert.IsType<ConfirmedOrder>(OrderOf("ORDER-7").Value);               // 在庫の引き当てと確定は止まらない
        Assert.Equal(99m, Stock.AvailableOf("W1234"));

        // 受け付けられないままでも、なくなるまで繰り返す配信は止まる（送り直しを待つメッセージは数えない）
        await DispatchAllAsync();
        Assert.True(IsPending<OrderPlacedDto>(e => e.OrderId == "ORDER-7"));
        Assert.False(Orders.IsAcknowledged("ORDER-7"));

        // 送信サービスが受け付けるようになった後の配信: 同じ OrderPlaced がもう一度届き、送り直して記録し、配信済みになる
        mail.Accepts = true;
        await Relay.DispatchPendingAsync();

        Assert.Equal(1, mail.SentTo("ORDER-7"));
        Assert.True(Orders.IsAcknowledged("ORDER-7"));
        Assert.Equal(1, AcknowledgmentEventsOf("ORDER-7"));
        Assert.False(IsPending<OrderPlacedDto>(e => e.OrderId == "ORDER-7"));
        Assert.Equal(99m, Stock.AvailableOf("W1234")); // 在庫の引き当ては、もう一度届いた OrderPlaced を処理済みとして捨てた
    }

    [Fact]
    public async Task 送信と記録の間で落ちると_もう一度届いたときに確認メールが2回送られ_記録は1つだけ残る_crashBetweenSendAndRecordSendsSecondMail()
    {
        await PlaceOrderAsync("ORDER-10", "W1234", 1m);
        mail.CrashAfterNextSend = true;

        // 送信サービスは受け付けたが、送ったことを記録する前に落ちた（例外）。OrderPlaced は配信済みにならない
        await Assert.ThrowsAsync<InvalidOperationException>(() => Relay.DispatchPendingAsync());
        Assert.Equal(1, mail.SentTo("ORDER-10"));
        Assert.False(Orders.IsAcknowledged("ORDER-10"));
        Assert.True(IsPending<OrderPlacedDto>(e => e.OrderId == "ORDER-10"));

        await DispatchAllAsync();

        Assert.Equal(2, mail.SentTo("ORDER-10")); // acknowledge-order.md の「決めたこと」にある危険
        Assert.True(Orders.IsAcknowledged("ORDER-10"));
        Assert.Equal(99m, Stock.AvailableOf("W1234"));
    }

    // ハンドラーは成功したが、その後で配信が失敗した場合（配信済みの記録の前に落ちた）を再現する
    private static async Task FailAfter(Task handling)
    {
        await handling;
        throw new InvalidOperationException("配信済みにする前にプロセスが落ちた");
    }

    /// <summary>メール送信サービス（外の世界）の代わり。受け付けるかどうかと、送信の後に落ちるかをテストから決める</summary>
    private sealed class MailServiceStub : IMailServiceClient
    {
        private readonly List<string> sent = [];
        private readonly List<string> refused = [];

        public bool Accepts { get; set; } = true;
        public bool CrashAfterNextSend { get; set; }

        public Task<bool> SendAsync(string toAddress, string htmlBody)
        {
            if (!Accepts)
            {
                refused.Add(htmlBody);
                return Task.FromResult(false);
            }

            sent.Add(htmlBody); // ここでメールは外の世界に出ている
            if (CrashAfterNextSend)
            {
                CrashAfterNextSend = false;
                throw new InvalidOperationException("送信の後、送ったことを記録する前にプロセスが落ちた");
            }
            return Task.FromResult(true);
        }

        // 確認メールの本文には注文 ID が入っている
        public int SentTo(string orderId) => sent.Count(body => body.Contains($" {orderId} "));

        public int RefusedTo(string orderId) => refused.Count(body => body.Contains($" {orderId} "));
    }
}
