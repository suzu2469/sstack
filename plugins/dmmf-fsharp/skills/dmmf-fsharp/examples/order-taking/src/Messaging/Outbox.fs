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
/// 実装は冪等にする（処理済みのメッセージ ID を、状態の保存と同じトランザクションで記録する）。
type MessageHandler =
    { CanHandle: obj -> bool
      Handle: OutboxMessage -> Async<unit> }

module MessageHandler =

    /// 特定のイベント DTO を受け取るハンドラーを作る。handle には メッセージ ID とイベントが渡される
    let forEvent<'TEvent> (handle: Guid -> 'TEvent -> Async<unit>) : MessageHandler =
        { CanHandle = fun payload -> payload :? 'TEvent
          Handle = fun message -> handle message.Id (message.Payload :?> 'TEvent) }
