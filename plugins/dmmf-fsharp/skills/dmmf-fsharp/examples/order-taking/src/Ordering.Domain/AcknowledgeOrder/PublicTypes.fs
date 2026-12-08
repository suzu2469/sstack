// 流れは docs/workflows/acknowledge-order.md（ワークフローの文書）、守る性質は docs/workflows/acknowledge-order.qnt（形式仕様）。型より先にそちらを読む。
namespace Ordering.Domain.AcknowledgeOrder

open Ordering.Domain.Common

// =====================================================================
// 「確認メールを送る」ワークフロー（コマンド）
// 注文を受け付けたこと（OrderPlaced）を、アウトボックス経由で受け取って動く。
// 本の PlaceOrder では最後のステップだったが、メール送信は外の世界への副作用で、注文の保存と同じトランザクションに入れられない。
// そこで、保存（コミット）が済んでから動く別のワークフローに分けた（本の「長く続くワークフローは、外の世界を待つところで分ける」）。
//
// 外部への副作用を含むので、このワークフローはトランザクションで包まない。
// 2回目の送信は、業務の記録（この注文に確認メールを送ったか）で防ぐ。
// =====================================================================

// ---- 入力 ----
type AcknowledgeOrderCommand = { OrderId: OrderId }

// ---- 出力 ----
type OrderAcknowledgmentSent =
    { OrderId: OrderId
      EmailAddress: EmailAddress }

[<RequireQualifiedAccess>]
type AcknowledgeOrderResult =
    /// 確認メールを送った
    | AcknowledgmentSent of OrderAcknowledgmentSent
    /// すでに送ってあるので送らなかった（同じイベントが2回届いた場合など）
    | AlreadyAcknowledged
    /// 送信サービスが受け付けなかった（本と同じく、注文の失敗にはしない）
    | NotSent

// ---- エラー ----
[<RequireQualifiedAccess>]
type AcknowledgeOrderError = OrderNotFound of OrderId

// ---- 依存（I/O） ----
type HtmlString = HtmlString of string

type OrderAcknowledgment =
    { EmailAddress: EmailAddress
      Letter: HtmlString }

type CreateOrderAcknowledgmentLetter = PricedOrder -> HtmlString

type SendResult =
    | Sent
    | NotSent

type SendOrderAcknowledgment = OrderAcknowledgment -> Async<SendResult>

/// この注文に確認メールを送ったか
type WasAcknowledged = OrderId -> Async<bool>

/// 確認メールを送ったことと、他のコンテキストに知らせるイベントを、まとめて保存する
type SaveAcknowledgment = OrderAcknowledgmentSent -> Async<unit>

// ---- ワークフロー本体 ----
// 読み込み（注文、送ったかどうか）→ 判断 → 送信 → 保存（送ったことの記録）
type AcknowledgeOrderWorkflow =
    AcknowledgeOrderCommand -> Async<Result<AcknowledgeOrderResult, AcknowledgeOrderError>>
