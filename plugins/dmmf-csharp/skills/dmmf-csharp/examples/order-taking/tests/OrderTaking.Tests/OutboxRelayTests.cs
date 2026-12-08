using Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace OrderTaking.Tests;

// アウトボックスの配信（OutboxRelay）のテスト。ハンドラーとアウトボックスはテスト用の小さな実装にする。
// docs/workflows/event-flow.qnt の配信（startDelivery → 各ハンドラー → finishDelivery）と同じ決まりを確かめる:
// すべてのハンドラーが処理し終え、どれも「あとで送り直す」と答えなかったメッセージだけを配信済みにする。
public class OutboxRelayTests
{
    private sealed record Mail(string OrderId);
    private sealed record Invoice(string OrderId);

    private sealed class InMemoryOutbox : IOutboxSource
    {
        private readonly List<OutboxMessage> messages = [];
        private readonly HashSet<Guid> dispatched = [];

        public OutboxMessage Add(object payload)
        {
            var message = OutboxMessage.Create(payload, DateTimeOffset.UnixEpoch);
            messages.Add(message);
            return message;
        }

        public IReadOnlyList<OutboxMessage> GetPending() => messages.Where(m => !dispatched.Contains(m.Id)).ToList();

        public void MarkDispatched(Guid messageId) => dispatched.Add(messageId);
    }

    /// <summary>届いたメッセージを記録し、answer の答えを返す（例外も投げられる）</summary>
    private sealed class ScriptedHandler(Func<object, HandlingOutcome> answer) : IMessageHandler
    {
        public List<object> Received { get; } = [];

        public bool CanHandle(object payload) => true;

        public Task<HandlingOutcome> HandleAsync(OutboxMessage message)
        {
            Received.Add(message.Payload);
            return Task.FromResult(answer(message.Payload));
        }
    }

    private static OutboxRelay CreateRelay(InMemoryOutbox outbox, params IMessageHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOutboxSource>(outbox);
        foreach (var handler in handlers)
            services.AddSingleton(handler);
        services.AddSingleton<OutboxRelay>();
        return services.BuildServiceProvider().GetRequiredService<OutboxRelay>();
    }

    private static HandlingOutcome RetryMail(object payload) =>
        payload is Mail ? new RetryLater("送信サービスが受け付けなかった") : new Handled();

    [Fact]
    public async Task あとで送り直すと答えたメッセージは配信済みにならず_後ろのメッセージは同じ回に配信される()
    {
        var outbox = new InMemoryOutbox();
        var mail = outbox.Add(new Mail("ORDER-1"));
        outbox.Add(new Invoice("ORDER-1"));
        var handler = new ScriptedHandler(RetryMail);

        var dispatched = await CreateRelay(outbox, handler).DispatchPendingAsync();

        Assert.Equal(1, dispatched);
        Assert.Equal(mail, Assert.Single(outbox.GetPending()));
        Assert.Equal(2, handler.Received.Count); // 送り直しを待つメッセージの後ろにも届けた
    }

    [Fact]
    public async Task 送り直しを待つメッセージしか残っていなければ配信済みの数は0なので_なくなるまで繰り返す配信が止まる()
    {
        var outbox = new InMemoryOutbox();
        outbox.Add(new Mail("ORDER-1"));
        var handler = new ScriptedHandler(RetryMail);
        var relay = CreateRelay(outbox, handler);

        var runs = 0;
        while (await relay.DispatchPendingAsync() > 0 && runs < 10) runs++;

        Assert.Equal(0, runs);
        Assert.Single(outbox.GetPending());
        Assert.Single(handler.Received); // この回では1回だけ届け、次の配信でまた届ける
        Assert.Equal(0, await relay.DispatchPendingAsync());
        Assert.Equal(2, handler.Received.Count);
    }

    [Fact]
    public async Task どれか1つのハンドラーがあとで送り直すと答えたら配信済みにしない_ほかのハンドラーにも届ける()
    {
        var outbox = new InMemoryOutbox();
        outbox.Add(new Mail("ORDER-1"));
        var mailHandler = new ScriptedHandler(RetryMail);
        var stockHandler = new ScriptedHandler(_ => new Handled());

        var dispatched = await CreateRelay(outbox, mailHandler, stockHandler).DispatchPendingAsync();

        Assert.Equal(0, dispatched);
        Assert.Single(outbox.GetPending());
        Assert.Single(stockHandler.Received); // 送り直しを待つハンドラーの後ろのハンドラーにも届けた
    }

    [Fact]
    public async Task 送り直しを待っていたメッセージは_次の配信でハンドラーが処理し終えたら配信済みになる()
    {
        var outbox = new InMemoryOutbox();
        outbox.Add(new Mail("ORDER-1"));
        var accepts = false;
        var handler = new ScriptedHandler(_ => accepts ? new Handled() : new RetryLater("送信サービスが受け付けなかった"));
        var relay = CreateRelay(outbox, handler);

        Assert.Equal(0, await relay.DispatchPendingAsync());
        accepts = true;
        Assert.Equal(1, await relay.DispatchPendingAsync());

        Assert.Empty(outbox.GetPending());
        Assert.Equal(2, handler.Received.Count);
    }

    [Fact]
    public async Task ハンドラーが例外を投げたら配信済みにせず_次の配信でもう一度届ける()
    {
        var outbox = new InMemoryOutbox();
        outbox.Add(new Invoice("ORDER-1"));
        var broken = true;
        var handler = new ScriptedHandler(_ => broken ? throw new InvalidOperationException("DB に接続できません") : new Handled());
        var relay = CreateRelay(outbox, handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => relay.DispatchPendingAsync());
        Assert.Single(outbox.GetPending());

        broken = false;
        Assert.Equal(1, await relay.DispatchPendingAsync());
        Assert.Empty(outbox.GetPending());
    }
}
