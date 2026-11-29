using Ordering.Domain.AcknowledgeOrder;
using Ordering.Domain.Common;
using SharedKernel;

namespace OrderTaking.Tests;

// 確認メールのワークフローのテスト。読み込み・送信・保存の依存は delegate なので、記録して確かめる。
public class AcknowledgeOrderTests
{
    private static PricedOrder CreatePricedOrder()
    {
        var address = new Address(
            String50.Create("AddressLine1", "千代田1-1").ValueOrThrow(),
            null,
            String50.Create("City", "千代田区").ValueOrThrow(),
            ZipCode.Create("ZipCode", "100-0001").ValueOrThrow());

        return new PricedOrder(
            OrderId.Create("OrderId", "ORDER-1").ValueOrThrow(),
            new CustomerInfo(
                new PersonalName(String50.Create("FirstName", "太郎").ValueOrThrow(), String50.Create("LastName", "山田").ValueOrThrow()),
                EmailAddress.Create("EmailAddress", "taro@example.com").ValueOrThrow()),
            address,
            address,
            BillingAmount.Create("BillingAmount", 0m).ValueOrThrow(),
            []);
    }

    private sealed class Recorder
    {
        public List<string> Sent { get; } = [];
        public List<OrderAcknowledgmentSent> Saved { get; } = [];
    }

    private static AcknowledgeOrderWorkflow Create(
        OrderState? state, Recorder recorder, bool alreadyAcknowledged = false, bool accepted = true) =>
        AcknowledgeOrderImplementation.Create(
            findOrder: _ => Task.FromResult(state),
            wasAcknowledged: _ => Task.FromResult(alreadyAcknowledged),
            createLetter: _ => new HtmlString("<p>ありがとうございます</p>"),
            sendAcknowledgment: acknowledgment =>
            {
                recorder.Sent.Add(acknowledgment.EmailAddress.Value);
                return Task.FromResult<SendResult>(accepted ? new Sent() : new NotSent());
            },
            saveAcknowledgment: acknowledgment =>
            {
                recorder.Saved.Add(acknowledgment);
                return Task.CompletedTask;
            });

    [Fact]
    public async Task 受け付けた注文に確認メールを送り_送ったことを保存する()
    {
        var order = CreatePricedOrder();
        OrderState state = new PendingStockOrder(order);
        var recorder = new Recorder();

        var result = await Create(state, recorder)(new AcknowledgeOrderCommand(order.OrderId));

        var acknowledged = Assert.IsType<Ok<AcknowledgeOrderResult>>(result.Value).Value;
        Assert.IsType<OrderAcknowledgmentSent>(acknowledged.Value);
        Assert.Equal(new[] { "taro@example.com" }, recorder.Sent);
        Assert.Single(recorder.Saved);
    }

    [Fact]
    public async Task すでに送ってあればもう一度は送らない()
    {
        var order = CreatePricedOrder();
        OrderState state = new ConfirmedOrder(order);
        var recorder = new Recorder();

        var result = await Create(state, recorder, alreadyAcknowledged: true)(new AcknowledgeOrderCommand(order.OrderId));

        var acknowledged = Assert.IsType<Ok<AcknowledgeOrderResult>>(result.Value).Value;
        Assert.IsType<AlreadyAcknowledged>(acknowledged.Value);
        Assert.Empty(recorder.Sent);
        Assert.Empty(recorder.Saved);
    }

    [Fact]
    public async Task 送信サービスが受け付けなければ送ったことは保存しない()
    {
        var order = CreatePricedOrder();
        OrderState state = new PendingStockOrder(order);
        var recorder = new Recorder();

        var result = await Create(state, recorder, accepted: false)(new AcknowledgeOrderCommand(order.OrderId));

        var acknowledged = Assert.IsType<Ok<AcknowledgeOrderResult>>(result.Value).Value;
        Assert.IsType<AcknowledgmentNotSent>(acknowledged.Value);
        Assert.Empty(recorder.Saved);
    }

    [Fact]
    public async Task 注文が見つからなければエラー()
    {
        var order = CreatePricedOrder();
        var recorder = new Recorder();

        var result = await Create(null, recorder)(new AcknowledgeOrderCommand(order.OrderId));

        Assert.IsType<Err<OrderNotFound>>(result.Value);
        Assert.Empty(recorder.Sent);
    }
}
