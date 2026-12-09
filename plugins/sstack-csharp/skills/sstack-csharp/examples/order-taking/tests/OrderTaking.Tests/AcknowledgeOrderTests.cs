using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;
using SharedKernel;

namespace OrderTaking.Tests;

// 確認メールのワークフローのテスト。読み込み・送信・保存の依存は delegate なので、記録して確かめる。
// テストの名前の後ろは、docs/workflows/acknowledge-order.qnt の同じ場合のシナリオ（run）。
public class AcknowledgeOrderTests
{
    private static PricedOrder CreatePricedOrder()
    {
        var address = new Address(
            String50.Create("AddressLine1", "千代田1-1").ValueOrThrow(),
            null,
            String50.Create("City", "千代田区").ValueOrThrow(),
            ZipCode.Create("ZipCode", "100-0001").ValueOrThrow());
        var productCode = ProductCode.Create("ProductCode", "W1234").ValueOrThrow();
        var line = new PricedOrderLine(
            OrderLineId.Create("OrderLineId", "LINE-1").ValueOrThrow(),
            productCode,
            OrderQuantity.Create("Quantity", productCode, 1m).ValueOrThrow(),
            Price.Create("Price", 0m).ValueOrThrow());

        return new PricedOrder(
            OrderId.Create("OrderId", "ORDER-1").ValueOrThrow(),
            new CustomerInfo(
                new PersonalName(String50.Create("FirstName", "太郎").ValueOrThrow(), String50.Create("LastName", "山田").ValueOrThrow()),
                EmailAddress.Create("EmailAddress", "taro@example.com").ValueOrThrow()),
            address,
            address,
            BillingAmount.Create("BillingAmount", 0m).ValueOrThrow(),
            NonEmptyList.Create("Lines", new[] { line }).ValueOrThrow());
    }

    /// <summary>送信サービス（受け付けた宛先）と、保存先（送ったことの記録）の代わり</summary>
    private sealed class Recorder
    {
        public List<string> Sent { get; } = [];
        public List<OrderAcknowledgmentSent> Saved { get; } = [];
    }

    /// <param name="mailAnswers">送信サービスの答え（実行ごとに先頭から使う。空なら受け付ける）</param>
    private static AcknowledgeOrderWorkflow Create(
        OrderState? state, Recorder recorder, bool alreadyAcknowledged = false, Queue<bool>? mailAnswers = null) =>
        AcknowledgeOrderImplementation.Create(
            findOrder: _ => Task.FromResult(state),
            wasAcknowledged: orderId => Task.FromResult(
                alreadyAcknowledged || recorder.Saved.Any(saved => saved.OrderId == orderId)),
            createLetter: _ => new HtmlString("<p>ありがとうございます</p>"),
            sendAcknowledgment: acknowledgment =>
            {
                var accepted = mailAnswers is not { Count: > 0 } || mailAnswers.Dequeue();
                if (accepted) recorder.Sent.Add(acknowledgment.EmailAddress.Value);
                return Task.FromResult<SendResult>(accepted ? new Sent() : new NotSent());
            },
            saveAcknowledgment: acknowledgment =>
            {
                recorder.Saved.Add(acknowledgment);
                return Task.CompletedTask;
            });

    [Fact]
    public async Task 受け付けた注文に確認メールを送り_送ったことを保存する_placedOrderGetsMail()
    {
        var order = CreatePricedOrder();
        OrderState state = new PendingStockOrder(order);
        var recorder = new Recorder();

        var result = await Create(state, recorder)(new AcknowledgeOrderCommand(order.OrderId));

        var acknowledged = Assert.IsType<Ok<AcknowledgeOrderResult>>(result.Value).Value;
        Assert.IsType<OrderAcknowledgmentSent>(acknowledged.Value);
        Assert.Equal(new[] { "taro@example.com" }, recorder.Sent);
        Assert.Equal(order.OrderId, Assert.Single(recorder.Saved).OrderId);
    }

    [Fact]
    public async Task すでに送ってあればもう一度は送らない_alreadyAcknowledgedOrderGetsNoSecondMail()
    {
        var order = CreatePricedOrder();
        OrderState state = new ConfirmedOrder(order);
        var recorder = new Recorder();
        var acknowledgeOrder = Create(state, recorder);

        await acknowledgeOrder(new AcknowledgeOrderCommand(order.OrderId));
        var result = await acknowledgeOrder(new AcknowledgeOrderCommand(order.OrderId));

        var acknowledged = Assert.IsType<Ok<AcknowledgeOrderResult>>(result.Value).Value;
        Assert.IsType<AlreadyAcknowledged>(acknowledged.Value);
        Assert.Single(recorder.Sent);
        Assert.Single(recorder.Saved);
    }

    [Fact]
    public async Task 送信サービスが受け付けなければ何も保存せず_送り直して受け付けられたらそこで送って記録する_refusedMailRecordsNothing()
    {
        var order = CreatePricedOrder();
        OrderState state = new PendingStockOrder(order);
        var recorder = new Recorder();
        var acknowledgeOrder = Create(state, recorder, mailAnswers: new Queue<bool>([false, true]));

        var refused = await acknowledgeOrder(new AcknowledgeOrderCommand(order.OrderId));

        Assert.IsType<AcknowledgmentNotSent>(Assert.IsType<Ok<AcknowledgeOrderResult>>(refused.Value).Value.Value);
        Assert.Empty(recorder.Sent);
        Assert.Empty(recorder.Saved);

        // 送り直し（OrderPlaced がもう一度届いた）
        var retried = await acknowledgeOrder(new AcknowledgeOrderCommand(order.OrderId));

        Assert.IsType<OrderAcknowledgmentSent>(Assert.IsType<Ok<AcknowledgeOrderResult>>(retried.Value).Value.Value);
        Assert.Single(recorder.Sent);
        Assert.Single(recorder.Saved);
    }

    [Fact]
    public async Task 注文が見つからなければエラーで_メールは送らない_unknownOrderIsNotFound()
    {
        var order = CreatePricedOrder();
        var recorder = new Recorder();

        var result = await Create(null, recorder)(new AcknowledgeOrderCommand(order.OrderId));

        Assert.IsType<Err<OrderNotFound>>(result.Value);
        Assert.Empty(recorder.Sent);
        Assert.Empty(recorder.Saved);
    }
}
