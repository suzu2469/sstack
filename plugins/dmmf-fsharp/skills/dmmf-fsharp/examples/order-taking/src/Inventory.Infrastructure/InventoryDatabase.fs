namespace Inventory.Infrastructure

open System
open System.Collections.Generic
open Messaging

/// 1つのトランザクションでまとめて反映する変更
type InventoryChange =
    | DecreaseStock of productCode: string * quantity: decimal
    | AddToOutbox of payload: obj
    | MarkProcessed of messageId: Guid

/// 在庫コンテキストの DB（本番では DB の接続とトランザクション）。
/// 在庫・アウトボックス・処理済みメッセージを同じ DB に置き、Commit で1つのトランザクションとしてまとめて反映する（ルール15）。
type InventoryDatabase() =
    let gate = obj ()
    let stock = Dictionary<string, decimal>(dict [ "W1234", 100m; "W5678", 5m; "G123", 50m ])
    let outbox = ResizeArray<OutboxMessage>()
    let dispatched = HashSet<Guid>()
    let processed = HashSet<Guid>()

    member _.AvailableOf(productCode: string) : decimal =
        lock gate (fun () ->
            match stock.TryGetValue productCode with
            | true, quantity -> quantity
            | false, _ -> 0m)

    member _.IsProcessed(messageId: Guid) : bool =
        lock gate (fun () -> processed.Contains messageId)

    /// 変更のリストを、すべて反映するか、何も反映しないかのどちらかにする
    member this.Commit(changes: InventoryChange list) =
        let now = DateTimeOffset.UtcNow

        lock gate (fun () ->
            for change in changes do
                match change with
                | DecreaseStock(code, quantity) -> stock[code] <- this.AvailableOfUnlocked code - quantity
                | AddToOutbox payload -> outbox.Add(OutboxMessage.create payload now)
                | MarkProcessed messageId -> processed.Add messageId |> ignore)

    member private _.AvailableOfUnlocked(productCode: string) =
        match stock.TryGetValue productCode with
        | true, quantity -> quantity
        | false, _ -> 0m

    member _.Outbox: OutboxSource =
        { GetPending =
            fun () -> lock gate (fun () -> outbox |> Seq.filter (fun m -> not (dispatched.Contains m.Id)) |> List.ofSeq)
          MarkDispatched = fun messageId -> lock gate (fun () -> dispatched.Add messageId |> ignore) }
