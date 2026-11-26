/// 在庫コンテキストのイベントを受けて、注文を確定・取り消しする（ルール15）。
/// 読み込み → 純粋なワークフロー → 書き込み（注文の新しい状態・公開イベント・処理済みの記録を1つのトランザクションで）。
module Ordering.Infrastructure.StockReservationHandlers

open System
open Messaging
open Inventory.Contracts
open Ordering.Domain.Common
open Ordering.Domain.ApplyStockReservation

let private newState (applied: ApplyStockReservationEvent) : OrderState =
    match applied with
    | OrderConfirmed order -> Confirmed order
    | OrderCancelled(order, shortProducts) -> Cancelled(order, shortProducts)

let private apply
    (database: OrderingDatabase)
    (applyStockReservation: ApplyStockReservationWorkflow)
    (messageId: Guid)
    (orderId: string)
    (outcome: StockReservationOutcome)
    =
    // 同じメッセージが2回届いても、2回反映しない（冪等）
    if not (database.IsProcessed messageId) then
        // 注文はアウトボックスより先に（同じトランザクションで）保存されているので、必ず見つかる
        let currentState =
            match database.TryFindOrder orderId with
            | Some state -> state
            | None -> failwith $"注文 {orderId} が見つかりません"

        match applyStockReservation { CurrentState = currentState; Outcome = outcome } with
        | Ok applied ->
            database.Commit
                [ MarkProcessed messageId
                  SaveOrder(newState applied)
                  AddToOutbox(EventMapping.stockReservationToContract applied) ]
        | Error(OrderAlreadyResolved _) ->
            // すでに確定・取り消し済み。重複配信などで起こりうるので、処理済みにして何もしない
            database.Commit [ MarkProcessed messageId ]

let create (database: OrderingDatabase) (applyStockReservation: ApplyStockReservationWorkflow) : MessageHandler list =
    [
      // 在庫が引き当てられた → 注文を確定する
      MessageHandler.forEvent<StockReservedDto> (fun messageId reserved ->
          async { apply database applyStockReservation messageId reserved.OrderId (InventoryAdapter.fromReserved reserved) })
      // 在庫が足りなかった → 注文を取り消す
      MessageHandler.forEvent<StockReservationFailedDto> (fun messageId failed ->
          async { apply database applyStockReservation messageId failed.OrderId (InventoryAdapter.fromFailed failed) }) ]
