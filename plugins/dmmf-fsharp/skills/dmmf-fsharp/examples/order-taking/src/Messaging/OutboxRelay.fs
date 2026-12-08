namespace Messaging

open System
open System.Threading.Tasks
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging

/// 各コンテキストのアウトボックスから未配信のメッセージを取り出し、ハンドラーに渡す。
/// 受け取るハンドラーがすべて処理し終え、どれも「あとで送り直す」（HandlerOutcome.RetryLater）と答えなかったメッセージだけを配信済みにする。
/// 送り直しを頼まれたメッセージは配信済みにせず、次の配信でもう一度届ける。その後ろのメッセージの配信は止めない。
/// ハンドラーが例外を投げたら配信済みにしない（次回もう一度配信する）。
/// 本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形に置き換えてよい。
module OutboxRelay =

    /// 1件のメッセージを、受け取るハンドラーすべてに渡す（どれかが送り直しを頼んでも、残りのハンドラーにも渡す）。
    /// どれか1つでも RetryLater と答えたら RetryLater
    let private deliver (handlers: MessageHandler list) (message: OutboxMessage) : Async<HandlerOutcome> =
        async {
            let! outcomes =
                handlers
                |> List.filter (fun handler -> handler.CanHandle message.Payload)
                |> List.map (fun handler -> handler.Handle message)
                |> Async.Sequential

            if outcomes |> Array.contains HandlerOutcome.RetryLater then
                return HandlerOutcome.RetryLater
            else
                return HandlerOutcome.Handled
        }

    /// 未配信のメッセージを1回ずつ配信し、配信済みにした数を返す（送り直しを待つメッセージは数えない）
    let dispatchPending (sources: OutboxSource list) (handlers: MessageHandler list) : Async<int> =
        async {
            let dispatched = ref 0

            for source in sources do
                for message in source.GetPending() do
                    match! deliver handlers message with
                    | HandlerOutcome.Handled ->
                        source.MarkDispatched message.Id
                        dispatched.Value <- dispatched.Value + 1
                    | HandlerOutcome.RetryLater -> () // 配信済みにしない。次の配信でもう一度届ける

            return dispatched.Value
        }

    /// 1回の配信で新しいイベントが生まれることがあるので、配信済みにしたメッセージがなくなるまで繰り返す。
    /// 送り直しを待つメッセージは数えないので、送り直しを頼み続けるメッセージがあっても繰り返しは終わる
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
