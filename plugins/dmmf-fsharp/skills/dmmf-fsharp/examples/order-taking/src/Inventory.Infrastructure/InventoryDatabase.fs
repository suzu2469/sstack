namespace Inventory.Infrastructure

open System
open System.Collections.Generic
open System.Threading
open Messaging

/// トランザクションの中でできる操作（本番では DB のトランザクションの中で SQL を発行する）
type InventoryTransaction =
    { Inbox: Inbox
      AvailableOf: string -> decimal
      SetStock: string -> decimal -> unit
      AddToOutbox: obj -> unit }

/// 在庫コンテキストの DB（本番では DB の接続）。
/// 在庫・アウトボックス・処理済みメッセージを同じ DB に置き、Transaction の中の書き込みを1つのトランザクションとしてまとめて反映する（ルール15）。
type InventoryDatabase() =
    let gate = obj ()
    let transactions = new SemaphoreSlim(1, 1)
    let stock = Dictionary<string, decimal>(dict [ "W1234", 100m; "W5678", 5m; "G123", 50m ])
    let outbox = ResizeArray<OutboxMessage>()
    let dispatched = HashSet<Guid>()
    let processed = HashSet<Guid>()

    let availableCommitted (productCode: string) : decimal =
        lock gate (fun () ->
            match stock.TryGetValue productCode with
            | true, quantity -> quantity
            | false, _ -> 0m)

    let isProcessedCommitted (messageId: Guid) : bool =
        lock gate (fun () -> processed.Contains messageId)

    /// コミット済みの在庫数を読む（テストや画面向けの読み込み用）
    member _.AvailableOf(productCode: string) : decimal = availableCommitted productCode

    /// work の中の書き込みを、work が成功したらすべて反映し、例外で終われば何も反映しない。
    /// トランザクションは1つずつ順に実行する（本番では DB の分離レベルや行ロックに任せる）。
    member _.Transaction(work: InventoryTransaction -> Async<'T>) : Async<'T> =
        async {
            do! transactions.WaitAsync() |> Async.AwaitTask

            try
                let pendingStock = Dictionary<string, decimal>()
                let pendingOutbox = ResizeArray<obj>()
                let pendingProcessed = HashSet<Guid>()

                let tx =
                    { Inbox =
                        { IsProcessed = fun messageId -> pendingProcessed.Contains messageId || isProcessedCommitted messageId
                          MarkProcessed = fun messageId -> pendingProcessed.Add messageId |> ignore }
                      AvailableOf =
                        fun productCode ->
                            match pendingStock.TryGetValue productCode with
                            | true, quantity -> quantity
                            | false, _ -> availableCommitted productCode
                      SetStock = fun productCode quantity -> pendingStock[productCode] <- quantity
                      AddToOutbox = fun payload -> pendingOutbox.Add payload }

                let! result = work tx

                // コミット
                let now = DateTimeOffset.UtcNow

                lock gate (fun () ->
                    for KeyValue(productCode, quantity) in pendingStock do
                        stock[productCode] <- quantity

                    for payload in pendingOutbox do
                        outbox.Add(OutboxMessage.create payload now)

                    for messageId in pendingProcessed do
                        processed.Add messageId |> ignore)

                return result
            finally
                transactions.Release() |> ignore
        }

    member _.Outbox: OutboxSource =
        { GetPending =
            fun () -> lock gate (fun () -> outbox |> Seq.filter (fun m -> not (dispatched.Contains m.Id)) |> List.ofSeq)
          MarkDispatched = fun messageId -> lock gate (fun () -> dispatched.Add messageId |> ignore) }
