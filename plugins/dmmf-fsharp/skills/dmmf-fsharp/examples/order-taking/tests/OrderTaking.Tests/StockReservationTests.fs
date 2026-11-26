module OrderTaking.Tests.StockReservationTests

open Xunit
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Domain.ApplyStockReservation
open Inventory.Domain.Common
open Inventory.Domain.ReserveStock

// 在庫の引き当て（在庫コンテキスト）と、その結果の反映（注文コンテキスト）のワークフローのテスト

let private orFail result =
    match result with
    | Ok value -> value
    | Error error -> failwith $"テストデータが不正です: %A{error}"

// ---- 在庫: ReserveStock ----

let private reserveStock (stock: (string * decimal) list) =
    Inventory.Domain.ReserveStock.Implementation.reserveStock (fun code ->
        let available =
            stock
            |> List.tryFind (fun (c, _) -> c = StockProductCode.value code)
            |> Option.map snd
            |> Option.defaultValue 0m

        StockQuantity.create "Stock" available |> orFail)

let private reserveCommand (lines: (string * decimal) list) : ReserveStockCommand =
    { ReserveStockCommand.OrderId = "ORDER-1"
      Lines =
        lines
        |> List.map (fun (code, quantity) ->
            { UnvalidatedReservationLine.ProductCode = code
              Quantity = quantity }) }

[<Fact>]
let ``在庫が足りれば引き当てる`` () =
    match reserveStock [ "W1234", 10m ] (reserveCommand [ "W1234", 10m ]) with
    | Ok(StockReserved _) -> ()
    | other -> failwith $"引き当てるはずでした: %A{other}"

[<Fact>]
let ``同じ製品の数量は合計して判定し_足りなければ1つも引き当てない`` () =
    match reserveStock [ "W1234", 10m; "G123", 100m ] (reserveCommand [ "W1234", 6m; "W1234", 6m; "G123", 1m ]) with
    | Ok(StockReservationFailed(_, shortProducts)) ->
        Assert.Equal<string list>([ "W1234" ], shortProducts |> List.map StockProductCode.value)
    | other -> failwith $"引き当てに失敗するはずでした: %A{other}"

// ---- 注文: ApplyStockReservation ----

let private createPricedOrder () : PricedOrder =
    // 状態遷移のテストなので、PlaceOrder ワークフローを通して価格計算済みの注文を作る
    let placeOrder =
        Ordering.Domain.PlaceOrder.Implementation.placeOrder
            (fun _ -> true)
            (fun address -> async { return Ok(CheckedAddress address) })
            (fun _ -> Price.create "Price" 10m |> orFail)
            (fun _ -> HtmlString "")
            (fun _ -> async { return Sent })

    let address =
        { UnvalidatedAddress.AddressLine1 = "千代田1-1"
          AddressLine2 = null
          City = "千代田区"
          ZipCode = "100-0001" }

    let order =
        { UnvalidatedOrder.OrderId = "ORDER-1"
          CustomerInfo =
            { UnvalidatedCustomerInfo.FirstName = "太郎"
              LastName = "山田"
              EmailAddress = "taro@example.com" }
          ShippingAddress = address
          BillingAddress = address
          Lines =
            [ { UnvalidatedOrderLine.OrderLineId = "LINE-1"
                ProductCode = "W1234"
                Quantity = 2m } ] }

    match placeOrder order |> Async.RunSynchronously with
    | Ok(OrderPlaced pricedOrder :: _) -> pricedOrder
    | other -> failwith $"注文の作成に失敗しました: %A{other}"

let private applyStockReservation =
    Ordering.Domain.ApplyStockReservation.Implementation.applyStockReservation

[<Fact>]
let ``引き当て待ちの注文は在庫が引き当てられたら確定する`` () =
    let pricedOrder = createPricedOrder ()

    match applyStockReservation { CurrentState = PendingStock pricedOrder; Outcome = StockWasReserved pricedOrder.OrderId } with
    | Ok(OrderConfirmed _) -> ()
    | other -> failwith $"確定するはずでした: %A{other}"

[<Fact>]
let ``引き当て待ちの注文は在庫が足りなければ取り消す`` () =
    let pricedOrder = createPricedOrder ()
    let shortProduct = ProductCode.create "ProductCode" "W1234" |> orFail

    match
        applyStockReservation
            { CurrentState = PendingStock pricedOrder
              Outcome = StockWasShort(pricedOrder.OrderId, [ shortProduct ]) }
    with
    | Ok(OrderCancelled(_, shortProducts)) -> Assert.Equal<string list>([ "W1234" ], shortProducts |> List.map ProductCode.value)
    | other -> failwith $"取り消すはずでした: %A{other}"

[<Fact>]
let ``確定済みの注文には反映しない`` () =
    let pricedOrder = createPricedOrder ()

    match applyStockReservation { CurrentState = Confirmed pricedOrder; Outcome = StockWasReserved pricedOrder.OrderId } with
    | Error(OrderAlreadyResolved _) -> ()
    | other -> failwith $"反映しないはずでした: %A{other}"
