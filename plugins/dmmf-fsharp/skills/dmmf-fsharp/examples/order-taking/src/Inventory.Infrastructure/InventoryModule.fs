/// 在庫コンテキストの入口。Host は compose を呼ぶだけにする。
/// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。
module Inventory.Infrastructure.InventoryModule

open Messaging
open Inventory.Domain.Common
open Inventory.Domain.ReserveStock

/// 在庫コンテキストを組み立てた結果
type InventoryServices =
    { Database: InventoryDatabase
      ReserveStock: ReserveStockWorkflow
      /// アウトボックス（配信の対象）
      Outbox: OutboxSource
      /// 他のコンテキストのイベントを受け取るハンドラー
      Handlers: MessageHandler list }

/// 合成ルート（ルール7）: ワークフローに依存（I/O）を部分適用して組み立てる
let compose () : InventoryServices =
    let database = InventoryDatabase() // 本番では DB 接続

    let reserveStock =
        Implementation.reserveStock (fun code ->
            match StockQuantity.create "Stock" (database.AvailableOf(StockProductCode.value code)) with
            | Ok quantity -> quantity
            | Error error -> failwith $"保存されている在庫数が不正です: %A{error}")

    { Database = database
      ReserveStock = reserveStock
      Outbox = database.Outbox
      Handlers = [ OrderPlacedHandler.create database reserveStock ] }
