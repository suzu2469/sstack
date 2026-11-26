namespace Ordering.Infrastructure

open System
open System.Collections.Generic
open Messaging
open Ordering.Domain.Common

/// 1つのトランザクションでまとめて反映する変更
type OrderingChange =
    | SaveOrder of OrderState
    | AddToOutbox of payload: obj
    | MarkProcessed of messageId: Guid

/// 注文コンテキストの DB（本番では DB の接続とトランザクション）。
/// 注文・アウトボックス・処理済みメッセージを同じ DB に置き、Commit で1つのトランザクションとしてまとめて反映する（ルール15）。
/// ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
type OrderingDatabase() =
    let gate = obj ()
    let orders = Dictionary<string, OrderState>()
    let outbox = ResizeArray<OutboxMessage>()
    let dispatched = HashSet<Guid>()
    let processed = HashSet<Guid>()

    member _.TryFindOrder(orderId: string) : OrderState option =
        lock gate (fun () ->
            match orders.TryGetValue orderId with
            | true, order -> Some order
            | false, _ -> None)

    member _.IsProcessed(messageId: Guid) : bool =
        lock gate (fun () -> processed.Contains messageId)

    /// 変更のリストを、すべて反映するか、何も反映しないかのどちらかにする
    member _.Commit(changes: OrderingChange list) =
        let now = DateTimeOffset.UtcNow

        lock gate (fun () ->
            for change in changes do
                match change with
                | SaveOrder order -> orders[OrderId.value (OrderState.pricedOrder order).OrderId] <- order
                | AddToOutbox payload -> outbox.Add(OutboxMessage.create payload now)
                | MarkProcessed messageId -> processed.Add messageId |> ignore)

    member _.Outbox: OutboxSource =
        { GetPending =
            fun () -> lock gate (fun () -> outbox |> Seq.filter (fun m -> not (dispatched.Contains m.Id)) |> List.ofSeq)
          MarkDispatched = fun messageId -> lock gate (fun () -> dispatched.Add messageId |> ignore) }
