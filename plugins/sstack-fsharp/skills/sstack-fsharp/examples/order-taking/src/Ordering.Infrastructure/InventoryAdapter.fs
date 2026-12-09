/// 腐敗防止層（ルール12）: 在庫コンテキストの公開イベント（Inventory.Contracts）を、注文の言葉に変換する。
/// 在庫側の契約が変わっても、直すのはここだけで済む。
module Ordering.Infrastructure.InventoryAdapter

open Inventory.Contracts
open Ordering.Domain.Common
open Ordering.Domain.ApplyStockReservation

// 在庫側から届くのは注文側が送った ID と製品コードなので、ここでの失敗はプログラミングエラー
let private orFail result =
    match result with
    | Ok value -> value
    | Error error -> failwith $"在庫コンテキストから想定外のデータが届きました: %A{error}"

let fromReserved (reserved: StockReservedDto) : StockReservationOutcome =
    StockWasReserved(OrderId.create "OrderId" reserved.OrderId |> orFail)

let fromFailed (failed: StockReservationFailedDto) : StockReservationOutcome =
    StockWasShort(
        OrderId.create "OrderId" failed.OrderId |> orFail,
        failed.ShortProductCodes |> List.map (fun code -> ProductCode.create "ProductCode" code |> orFail)
    )
