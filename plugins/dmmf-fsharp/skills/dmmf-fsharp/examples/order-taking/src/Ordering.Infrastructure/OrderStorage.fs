/// ワークフローの依存（I/O）の実装。ドメインが関数の型として宣言したものを、DB を使って実装する（ルール7）。
/// ここに書くのは「どう保存するか」だけ。何をいつ保存するかはワークフローが決める。
module Ordering.Infrastructure.OrderStorage

open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Domain.ApplyStockReservation
open Ordering.Domain.AcknowledgeOrder

/// 注文の保存とイベントのアウトボックスへの記録を、1つのトランザクションで行う（ルール15）
let savePlacedOrder (database: OrderingDatabase) : SavePlacedOrder =
    fun order events ->
        database.Transaction(fun tx ->
            async {
                tx.SaveOrder order

                for placed in events do
                    tx.AddToOutbox((EventMapping.toContract placed).Data)
            })

// 次の2つは、呼び出し側が始めたトランザクションの中で使う（読み込みから保存までを1つのトランザクションにする）

let findOrder (tx: OrderingTransaction) : FindOrder =
    fun orderId -> async { return tx.FindOrder(OrderId.value orderId) }

let saveResolvedOrder (tx: OrderingTransaction) : SaveResolvedOrder =
    fun order applied ->
        async {
            tx.SaveOrder order
            tx.AddToOutbox(EventMapping.stockReservationToContract applied)
        }

// 次の3つは、確認メールのワークフロー（トランザクションで包まない）が使う。保存は自分でトランザクションを持つ

let findCommittedOrder (database: OrderingDatabase) : FindOrder =
    fun orderId -> async { return database.TryFindOrder(OrderId.value orderId) }

let wasAcknowledged (database: OrderingDatabase) : WasAcknowledged =
    fun orderId -> async { return database.IsAcknowledged(OrderId.value orderId) }

/// 確認メールを送った記録と、公開イベントのアウトボックスへの記録を、1つのトランザクションで行う
let saveAcknowledgment (database: OrderingDatabase) : SaveAcknowledgment =
    fun sent ->
        database.Transaction(fun tx ->
            async {
                tx.MarkAcknowledged(OrderId.value sent.OrderId)
                tx.AddToOutbox(EventMapping.acknowledgmentToContract sent)
            })
