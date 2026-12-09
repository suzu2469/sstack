namespace Ordering.Infrastructure

open System
open System.Collections.Generic
open System.Threading
open Messaging
open Ordering.Domain.Common

/// トランザクションの中でできる操作（本番では DB のトランザクションの中で SQL を発行する）
type OrderingTransaction =
    { Inbox: Inbox
      FindOrder: string -> OrderState option
      SaveOrder: OrderState -> unit
      AddToOutbox: obj -> unit
      MarkAcknowledged: string -> unit }

/// 注文コンテキストの DB（本番では DB の接続）。
/// 注文・アウトボックス・処理済みメッセージを同じ DB に置き、Transaction の中の書き込みを1つのトランザクションとしてまとめて反映する（ルール15）。
/// ここでは簡単のため注文の状態（ドメイン型）をそのまま持つが、本番ではテーブルの行に変換して保存する（ルール8）。
type OrderingDatabase() =
    let gate = obj ()
    let transactions = new SemaphoreSlim(1, 1)
    let orders = Dictionary<string, OrderState>()
    let outbox = ResizeArray<OutboxMessage>()
    let dispatched = HashSet<Guid>()
    let processed = HashSet<Guid>()
    let acknowledged = HashSet<string>()

    let findCommitted (orderId: string) : OrderState option =
        lock gate (fun () ->
            match orders.TryGetValue orderId with
            | true, order -> Some order
            | false, _ -> None)

    let isProcessedCommitted (messageId: Guid) : bool =
        lock gate (fun () -> processed.Contains messageId)

    /// コミット済みの注文を読む（テストや画面向けの読み込み用）
    member _.TryFindOrder(orderId: string) : OrderState option = findCommitted orderId

    /// コミット済みの記録で、確認メールを送ったかを読む
    member _.IsAcknowledged(orderId: string) : bool =
        lock gate (fun () -> acknowledged.Contains orderId)

    /// work の中の書き込みを、work が成功したらすべて反映し、例外で終われば何も反映しない。
    /// トランザクションは1つずつ順に実行する（本番では DB の分離レベルや行ロックに任せる）。
    member _.Transaction(work: OrderingTransaction -> Async<'T>) : Async<'T> =
        async {
            do! transactions.WaitAsync() |> Async.AwaitTask

            try
                let pendingOrders = Dictionary<string, OrderState>()
                let pendingOutbox = ResizeArray<obj>()
                let pendingProcessed = HashSet<Guid>()
                let pendingAcknowledged = HashSet<string>()

                let tx =
                    { Inbox =
                        { IsProcessed = fun messageId -> pendingProcessed.Contains messageId || isProcessedCommitted messageId
                          MarkProcessed = fun messageId -> pendingProcessed.Add messageId |> ignore }
                      FindOrder =
                        fun orderId ->
                            match pendingOrders.TryGetValue orderId with
                            | true, order -> Some order
                            | false, _ -> findCommitted orderId
                      SaveOrder = fun order -> pendingOrders[OrderId.value (OrderState.pricedOrder order).OrderId] <- order
                      AddToOutbox = fun payload -> pendingOutbox.Add payload
                      MarkAcknowledged = fun orderId -> pendingAcknowledged.Add orderId |> ignore }

                let! result = work tx

                // コミット
                let now = DateTimeOffset.UtcNow

                lock gate (fun () ->
                    for KeyValue(orderId, order) in pendingOrders do
                        orders[orderId] <- order

                    for payload in pendingOutbox do
                        outbox.Add(OutboxMessage.create payload now)

                    for messageId in pendingProcessed do
                        processed.Add messageId |> ignore

                    for orderId in pendingAcknowledged do
                        acknowledged.Add orderId |> ignore)

                return result
            finally
                transactions.Release() |> ignore
        }

    member _.Outbox: OutboxSource =
        { GetPending =
            fun () -> lock gate (fun () -> outbox |> Seq.filter (fun m -> not (dispatched.Contains m.Id)) |> List.ofSeq)
          MarkDispatched = fun messageId -> lock gate (fun () -> dispatched.Add messageId |> ignore) }
