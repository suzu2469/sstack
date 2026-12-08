/// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
/// ここでするのは、DTO の変換とワークフローの呼び出しと、配信への答え（処理し終えたか、あとで送り直すか）だけ。
///
/// 他のハンドラーと違い、トランザクションで包まない（Inbox.receiveOnce も使わない）。
/// メール送信はトランザクションに入れられないので、包むとコミットの前に送ってしまうことがある。
/// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。
///
/// 送信サービスが受け付けなかった（NotSent）ときは、ワークフローは何も保存していないので、「あとで送り直す」と答える。
/// OutboxRelay は OrderPlaced を配信済みにせず、次の配信でもう一度届ける（acknowledge-order.md の「決めたこと」）。
/// もう一度届いた OrderPlaced は在庫の引き当てにも届くが、そちらは処理済みのメッセージの記録で捨てる。
module Ordering.Infrastructure.AcknowledgmentHandler

open Messaging
open Ordering.Contracts
open Ordering.Domain.Common
open Ordering.Domain.AcknowledgeOrder

let create (acknowledgeOrder: AcknowledgeOrderWorkflow) (log: string -> unit) : MessageHandler =
    MessageHandler.forEvent<OrderPlacedDto> (fun _ orderPlaced ->
        async {
            // 自分が保存した注文の ID なので、ここでの失敗はプログラミングエラー（例外でよい）
            let orderId =
                match OrderId.create "OrderId" orderPlaced.OrderId with
                | Ok orderId -> orderId
                | Error error -> failwith $"想定外の注文 ID です: %A{error}"

            match! acknowledgeOrder { AcknowledgeOrderCommand.OrderId = orderId } with
            | Ok(AcknowledgeOrderResult.AcknowledgmentSent _)
            | Ok AcknowledgeOrderResult.AlreadyAcknowledged -> return HandlerOutcome.Handled
            | Ok AcknowledgeOrderResult.NotSent -> return HandlerOutcome.RetryLater
            | Error error ->
                // 注文が見つからない。もう一度届けても結果は変わらないので、記録だけ残して終える（送り直さない）
                log $"確認メールを送れませんでした: %A{error}"
                return HandlerOutcome.Handled
        })
