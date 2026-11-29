/// 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ（ルール7・15）。
/// ここでするのは、DTO の変換とワークフローの呼び出しだけ。
///
/// 他のハンドラーと違い、トランザクションで包まない（Inbox.receiveOnce も使わない）。
/// メール送信はトランザクションに入れられないので、包むとコミットの前に送ってしまうことがある。
/// 2回目の送信は、ワークフローが「送ったかどうか」の記録を見て防ぐ。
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
            | Ok _ -> ()
            | Error error -> log $"確認メールを送れませんでした: %A{error}"
        })
