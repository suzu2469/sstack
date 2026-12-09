/// 在庫コンテキストの入口。Host は compose を呼ぶだけにする。
/// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。
module Inventory.Infrastructure.InventoryModule

open Messaging
open Inventory.Domain.ReserveStock

/// 在庫コンテキストを組み立てた結果
type InventoryServices =
    { Database: InventoryDatabase
      /// 在庫を引き当てる（1回の呼び出しが1つのトランザクション）
      ReserveStock: ReserveStockWorkflow
      /// アウトボックス（配信の対象）
      Outbox: OutboxSource
      /// 他のコンテキストのイベントを受け取るハンドラー
      Handlers: MessageHandler list }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる
let compose (log: string -> unit) : InventoryServices =
    let database = InventoryDatabase() // 本番では DB 接続

    // 読み込みから保存までを1つのトランザクションにするため、トランザクションごとに依存を渡して組み立てる
    let reserveStockIn: OrderPlacedHandler.ReserveStockIn =
        fun tx -> Implementation.reserveStock (StockStorage.getAvailableStock tx) (StockStorage.saveStockReservation tx)

    { Database = database
      ReserveStock = fun command -> database.Transaction(fun tx -> reserveStockIn tx command)
      Outbox = database.Outbox
      Handlers = [ OrderPlacedHandler.create database reserveStockIn log ] }
