namespace Messaging

open System
open System.Threading.Tasks
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging

/// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、ハンドラーに渡す。
/// ハンドラーが例外を投げたら配信済みにしない（次回もう一度配信する）。
/// 本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形に置き換えてよい。
module OutboxRelay =

    /// 未配信のメッセージを配信し、配信した数を返す
    let dispatchPending (sources: OutboxSource list) (handlers: MessageHandler list) : Async<int> =
        async {
            let dispatched = ref 0

            for source in sources do
                for message in source.GetPending() do
                    for handler in handlers |> List.filter (fun h -> h.CanHandle message.Payload) do
                        do! handler.Handle message

                    source.MarkDispatched message.Id
                    dispatched.Value <- dispatched.Value + 1

            return dispatched.Value
        }

    /// 1回の配信で新しいイベントが生まれることがあるので、なくなるまで繰り返す
    let rec dispatchAll (sources: OutboxSource list) (handlers: MessageHandler list) : Async<unit> =
        async {
            let! count = dispatchPending sources handlers

            if count > 0 then
                return! dispatchAll sources handlers
        }

/// アウトボックスを定期的に配信するバックグラウンド処理
type OutboxRelayService(sources: OutboxSource list, handlers: MessageHandler list, logger: ILogger<OutboxRelayService>) =
    inherit BackgroundService()

    override _.ExecuteAsync(stoppingToken) =
        task {
            while not stoppingToken.IsCancellationRequested do
                try
                    do! OutboxRelay.dispatchAll sources handlers |> Async.StartAsTask
                with ex ->
                    logger.LogError(ex, "アウトボックスの配信に失敗しました。次回もう一度配信します")

                do! Task.Delay(TimeSpan.FromMilliseconds 500.0, stoppingToken)
        }
        :> Task
