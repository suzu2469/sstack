namespace Messaging

open System

/// アウトボックスに記録するメッセージ（ルール15）。
/// 状態の保存と同じトランザクションで記録し、コミット後に OutboxRelay が配信する。
/// Payload は送り手の Contracts のイベント DTO。本番では JSON にシリアライズしてテーブルに保存する。
type OutboxMessage =
    { Id: Guid
      Payload: obj
      OccurredAt: DateTimeOffset }

module OutboxMessage =
    let create (payload: obj) (occurredAt: DateTimeOffset) : OutboxMessage =
        { Id = Guid.NewGuid()
          Payload = payload
          OccurredAt = occurredAt }

/// 各コンテキストのアウトボックス（本番では各コンテキストの DB のテーブル）
type OutboxSource =
    { GetPending: unit -> OutboxMessage list
      MarkDispatched: Guid -> unit }

/// イベントハンドラー。同じメッセージが2回以上届くことがある（少なくとも1回の配信）ので、
/// 実装は冪等にする（Inbox.receiveOnce を使い、処理済みのメッセージ ID を、状態の保存と同じトランザクションで記録する）。
/// ハンドラーに書くのは、腐敗防止層での変換・トランザクションの開始・ワークフローの呼び出しだけ。業務の判断はワークフローに置く。
type MessageHandler =
    { CanHandle: obj -> bool
      Handle: OutboxMessage -> Async<unit> }

module MessageHandler =

    /// 特定のイベント DTO を受け取るハンドラーを作る。handle には メッセージ ID とイベントが渡される
    let forEvent<'TEvent> (handle: Guid -> 'TEvent -> Async<unit>) : MessageHandler =
        { CanHandle = fun payload -> payload :? 'TEvent
          Handle = fun message -> handle message.Id (message.Payload :?> 'TEvent) }

/// 処理済みのメッセージの記録（受け取る側のコンテキストの DB のテーブル。本番では状態と同じ DB に置く）
type Inbox =
    { IsProcessed: Guid -> bool
      MarkProcessed: Guid -> unit }

module Inbox =

    /// 同じメッセージを2回処理しない（冪等。ルール15）。受け取る側のトランザクションの中で呼ぶ。
    /// 処理済みの記録はワークフローの書き込みと同じトランザクションに入るので、
    /// handle が例外で終われば記録ごと取り消され、メッセージはもう一度配信される。
    let receiveOnce (inbox: Inbox) (messageId: Guid) (handle: unit -> Async<unit>) : Async<unit> =
        async {
            if not (inbox.IsProcessed messageId) then
                inbox.MarkProcessed messageId
                do! handle ()
        }
