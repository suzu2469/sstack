using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Messaging;

/// <summary>
/// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、ハンドラーに渡す。
/// ハンドラーが例外を投げたら配信済みにしない（次回もう一度配信する）。
/// 本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形に置き換えてよい。
/// </summary>
public sealed class OutboxRelay(IEnumerable<IOutboxSource> sources, IServiceScopeFactory scopes)
{
    /// <returns>配信したメッセージの数</returns>
    public async Task<int> DispatchPendingAsync()
    {
        var dispatched = 0;
        foreach (var source in sources)
        {
            foreach (var message in source.GetPending())
            {
                using var scope = scopes.CreateScope();
                var handlers = scope.ServiceProvider.GetServices<IMessageHandler>()
                    .Where(handler => handler.CanHandle(message.Payload));

                foreach (var handler in handlers)
                    await handler.HandleAsync(message);

                source.MarkDispatched(message.Id);
                dispatched++;
            }
        }
        return dispatched;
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
                // 1回の配信で新しいイベントが生まれることがあるので、なくなるまで繰り返す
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
