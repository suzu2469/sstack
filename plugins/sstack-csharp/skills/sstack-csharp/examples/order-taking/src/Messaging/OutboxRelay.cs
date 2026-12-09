using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Messaging;

/// <summary>
/// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、受け取るハンドラーすべてに渡す。
/// すべてのハンドラーが処理し終え、どのハンドラーも「あとで送り直す」（RetryLater）と答えなかったメッセージだけを配信済みにする。
/// 「あとで送り直す」と答えたメッセージは配信済みにせず、次の配信でもう一度届ける。そのメッセージがあっても、後ろのメッセージの配信は止めない。
/// ハンドラーが例外を投げたら（インフラの障害）、そのメッセージは配信済みにせず、この回の配信をそこで止める（次回もう一度配信する）。
/// 本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形に置き換えてよい。
/// </summary>
public sealed class OutboxRelay(IEnumerable<IOutboxSource> sources, IServiceScopeFactory scopes, ILogger<OutboxRelay> logger)
{
    /// <returns>
    /// 配信済みにしたメッセージの数。「あとで送り直す」と答えたメッセージは数えない
    /// （数えると、それしか残っていなくても「なくなるまで繰り返す」配信が止まらない）
    /// </returns>
    public async Task<int> DispatchPendingAsync()
    {
        var dispatched = 0;
        foreach (var source in sources)
        {
            foreach (var message in source.GetPending())
            {
                var outcome = await DeliverAsync(message);

                // switch 文ではケースの漏れを指摘してもらえないので、switch 式で受ける
                var leftPending = outcome switch
                {
                    Handled => false,
                    RetryLater retry => LeavePending(message, retry),
                    null => throw new UnreachableException(),
                };
                if (leftPending) continue;

                source.MarkDispatched(message.Id);
                dispatched++;
            }
        }
        return dispatched;
    }

    /// <summary>
    /// 1件のメッセージを、受け取るハンドラーすべてに渡す（メッセージごとに DI のスコープを作る）。
    /// どれか1つでも「あとで送り直す」と答えたら、全体の答えも「あとで送り直す」。
    /// 処理済みの記録を持つハンドラーは、もう一度届いたメッセージを記録で捨てるので、送り直しても2回は反映しない。
    /// </summary>
    private async Task<HandlingOutcome> DeliverAsync(OutboxMessage message)
    {
        using var scope = scopes.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IMessageHandler>()
            .Where(handler => handler.CanHandle(message.Payload));

        HandlingOutcome outcome = new Handled();
        foreach (var handler in handlers)
            outcome = Combine(outcome, await handler.HandleAsync(message));
        return outcome;
    }

    private static HandlingOutcome Combine(HandlingOutcome soFar, HandlingOutcome next) => soFar switch
    {
        Handled => next,
        RetryLater => soFar,
        null => throw new UnreachableException(),
    };

    private bool LeavePending(OutboxMessage message, RetryLater retry)
    {
        logger.LogInformation(
            "メッセージ {MessageId} は配信済みにせず、次の配信でもう一度届けます: {Reason}", message.Id, retry.Reason);
        return true;
    }
}

/// <summary>アウトボックスを定期的に配信するバックグラウンド処理</summary>
public sealed class OutboxRelayService(OutboxRelay relay, ILogger<OutboxRelayService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 1回の配信で新しいイベントが生まれることがあるので、配信済みにしたものがなくなるまで繰り返す。
                // 「あとで送り直す」と答えたメッセージは数に入らないので、それだけが残れば止まり、次の周期でもう一度届ける
                while (await relay.DispatchPendingAsync() > 0) { }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "アウトボックスの配信に失敗しました。次回もう一度配信します");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);
        }
    }
}

public static class MessagingModule
{
    public static IServiceCollection AddMessaging(this IServiceCollection services)
    {
        services.AddSingleton<OutboxRelay>();
        services.AddHostedService<OutboxRelayService>();
        return services;
    }
}
