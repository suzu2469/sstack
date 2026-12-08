module OrderTaking.Tests.StockReservationTests

open Xunit
open SharedKernel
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
// 読み込みと保存の依存は関数なので、メモリ上の値を読み、保存された内容を記録して確かめる。

let private reserveStockWith (saved: ResizeArray<StockLevel list * ReserveStockEvent>) (stock: (string * decimal) list) =
    Inventory.Domain.ReserveStock.Implementation.reserveStock
        (fun code ->
            async {
                let available =
                    stock
                    |> List.tryFind (fun (c, _) -> c = StockProductCode.value code)
                    |> Option.map snd
                    |> Option.defaultValue 0m

                return StockQuantity.create "Stock" available |> orFail
            })
        (fun levels reserveEvent -> async { saved.Add((levels, reserveEvent)) })

let private reserveStock stock command =
    reserveStockWith (ResizeArray()) stock command |> Async.RunSynchronously

let private reserveCommandFor orderId (lines: (string * decimal) list) : ReserveStockCommand =
    { ReserveStockCommand.OrderId = orderId
      Lines =
        lines
        |> List.map (fun (code, quantity) ->
            { UnvalidatedReservationLine.ProductCode = code
              Quantity = quantity }) }

let private reserveCommand (lines: (string * decimal) list) : ReserveStockCommand = reserveCommandFor "ORDER-1" lines

/// 検証エラーで終わり、その項目名を返す。何も保存していないことも確かめる
let private rejectedField (saved: ResizeArray<StockLevel list * ReserveStockEvent>) result =
    match result with
    | Error(error: ValidationError) ->
        Assert.Empty saved
        error.FieldName
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

let private levelsOf (levels: StockLevel list) =
    levels |> List.map (fun level -> StockProductCode.value level.ProductCode, StockQuantity.value level.Quantity)

// 「仕様:」のコメントは、同じ場合を書いた形式仕様（docs/workflows/reserve-stock.qnt）のシナリオ（run）。

[<Fact>]
let ``在庫が足りれば引き当てる`` () =
    match reserveStock [ "W1234", 10m ] (reserveCommand [ "W1234", 10m ]) with
    | Ok(StockReserved _) -> ()
    | other -> failwith $"引き当てるはずでした: %A{other}"

// 仕様: enoughStockIsReservedTest
[<Fact>]
let ``引き当てたら_引き当て後の在庫とイベントを保存する`` () =
    let saved = ResizeArray()

    reserveStockWith saved [ "W1234", 10m; "G123", 100m ] (reserveCommand [ "W1234", 4m ])
    |> Async.RunSynchronously
    |> ignore

    let levels, reserveEvent = Assert.Single saved
    Assert.Equal<(string * decimal) list>([ "W1234", 6m ], levelsOf levels) // ほかの製品（G123）の在庫は書き込まない

    match reserveEvent with
    | StockReserved(order, lines) ->
        Assert.Equal("ORDER-1", OrderReference.value order)

        Assert.Equal<(string * decimal) list>(
            [ "W1234", 4m ],
            lines
            |> NonEmptyList.toList
            |> List.map (fun line -> StockProductCode.value line.ProductCode, ReservationQuantity.value line.Quantity)
        )
    | other -> failwith $"StockReserved のはずでした: %A{other}"

// 仕様: summedShortageReservesNothingTest
[<Fact>]
let ``同じ製品の数量は合計して判定し_足りなければ1つも引き当てない`` () =
    let saved = ResizeArray()

    match
        reserveStockWith saved [ "W1234", 10m; "G123", 100m ] (reserveCommand [ "W1234", 6m; "W1234", 6m; "G123", 1m ])
        |> Async.RunSynchronously
    with
    | Ok(StockReservationFailed(_, shortProducts)) ->
        Assert.Equal<string list>([ "W1234" ], shortProducts |> List.map StockProductCode.value)
        let levels, _ = Assert.Single saved // StockReservationFailed だけを保存し、在庫数は書き込まない
        Assert.Empty levels
    | other -> failwith $"引き当てに失敗するはずでした: %A{other}"

// 仕様: unrecordedProductIsShortTest
[<Fact>]
let ``在庫に記録のない製品は在庫数0として読み_足りなかったになる`` () =
    match reserveStock [ "W1234", 10m ] (reserveCommand [ "W0003", 1m ]) with
    | Ok(StockReservationFailed(_, shortProducts)) ->
        Assert.Equal<string list>([ "W0003" ], shortProducts |> List.map StockProductCode.value)
    | other -> failwith $"引き当てに失敗するはずでした: %A{other}"

// 仕様: malformedProductCodeSavesNothingTest
[<Fact>]
let ``製品コードの形式が不正なら検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()
    let result = reserveStockWith saved [ "W1234", 10m ] (reserveCommand [ "X1", 1m ]) |> Async.RunSynchronously
    Assert.Equal("ProductCode", rejectedField saved result)

// 仕様: emptyCommandSavesNothingTest
[<Fact>]
let ``明細が1つもなければ検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()
    let result = reserveStockWith saved [ "W1234", 10m ] (reserveCommand []) |> Async.RunSynchronously
    Assert.Equal("Lines", rejectedField saved result)

// 仕様: zeroQuantityLineSavesNothingTest
[<Fact>]
let ``数量が0の明細があれば検証エラーで_ほかの明細も引き当てない`` () =
    let saved = ResizeArray()

    let result =
        reserveStockWith saved [ "W1234", 10m; "G123", 100m ] (reserveCommand [ "W1234", 4m; "G123", 0m ])
        |> Async.RunSynchronously

    Assert.Equal("Quantity", rejectedField saved result)

[<Fact>]
let ``数量が負の明細も検証エラー`` () =
    let saved = ResizeArray()
    let result = reserveStockWith saved [ "W1234", 10m ] (reserveCommand [ "W1234", -1m ]) |> Async.RunSynchronously
    Assert.Equal("Quantity", rejectedField saved result)

// 仕様: quantityOverLimitSavesNothingTest
[<Fact>]
let ``数量が1000000を超えたら検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()
    let result = reserveStockWith saved [ "W1234", 10m ] (reserveCommand [ "W1234", 1000001m ]) |> Async.RunSynchronously
    Assert.Equal("Quantity", rejectedField saved result)

// 仕様: gizmoLimitIsInKilogramsTest
[<Fact>]
let ``ギズモの上限はkgで1000000_それを超えなければ検証を通り在庫と比べて判断する`` () =
    match reserveStock [ "G123", 100m ] (reserveCommandFor "ORDER-1" [ "G123", 1000000m ]) with
    | Ok(StockReservationFailed(_, shortProducts)) ->
        Assert.Equal<string list>([ "G123" ], shortProducts |> List.map StockProductCode.value)
    | other -> failwith $"在庫が足りなかったになるはずでした: %A{other}"

    let saved = ResizeArray()

    let result =
        reserveStockWith saved [ "G123", 100m ] (reserveCommandFor "ORDER-2" [ "G123", 1000000.01m ])
        |> Async.RunSynchronously

    Assert.Equal("Quantity", rejectedField saved result)

[<Fact>]
let ``ギズモの005kgも引き当てられる`` () =
    let saved = ResizeArray()

    match reserveStockWith saved [ "G123", 100m ] (reserveCommand [ "G123", 0.05m ]) |> Async.RunSynchronously with
    | Ok(StockReserved _) ->
        let levels, _ = Assert.Single saved
        Assert.Equal<(string * decimal) list>([ "G123", 99.95m ], levelsOf levels)
    | other -> failwith $"引き当てるはずでした: %A{other}"

// 仕様: malformedOrderIdIsValidationErrorTest
[<Fact>]
let ``注文IDの形式が不正なら検証エラー`` () =
    let saved = ResizeArray()
    let result = reserveStockWith saved [ "W1234", 10m ] (reserveCommandFor "" [ "W1234", 1m ]) |> Async.RunSynchronously
    Assert.Equal("OrderId", rejectedField saved result)

// ---- 注文: ApplyStockReservation ----

let private createPricedOrder () : PricedOrder =
    // 状態遷移のテストなので、PlaceOrder ワークフローを通して価格計算済みの注文を作る
    let placeOrder =
        Ordering.Domain.PlaceOrder.Implementation.placeOrder
            (fun _ -> true)
            (fun address -> async { return Ok(CheckedAddress address) })
            (fun _ -> Price.create "Price" 10m |> orFail)
            (fun _ _ -> async { return () })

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

let private applyWith (current: OrderState option) (saved: ResizeArray<OrderState * ApplyStockReservationEvent>) =
    Ordering.Domain.ApplyStockReservation.Implementation.applyStockReservation
        (fun _ -> async { return current })
        (fun order applied -> async { saved.Add((order, applied)) })

let private run workflow outcome = workflow outcome |> Async.RunSynchronously

[<Fact>]
let ``引き当て待ちの注文は在庫が引き当てられたら確定として保存する`` () =
    let pricedOrder = createPricedOrder ()
    let saved = ResizeArray()

    match run (applyWith (Some(PendingStock pricedOrder)) saved) (StockWasReserved pricedOrder.OrderId) with
    | Ok(OrderConfirmed _) ->
        match Assert.Single saved with
        | Confirmed _, _ -> ()
        | other -> failwith $"確定として保存するはずでした: %A{other}"
    | other -> failwith $"確定するはずでした: %A{other}"

[<Fact>]
let ``引き当て待ちの注文は在庫が足りなければ取り消しとして保存する`` () =
    let pricedOrder = createPricedOrder ()
    let shortProduct = ProductCode.create "ProductCode" "W1234" |> orFail
    let saved = ResizeArray()

    match run (applyWith (Some(PendingStock pricedOrder)) saved) (StockWasShort(pricedOrder.OrderId, [ shortProduct ])) with
    | Ok(OrderCancelled(_, shortProducts)) ->
        Assert.Equal<string list>([ "W1234" ], shortProducts |> List.map ProductCode.value)

        match Assert.Single saved with
        | Cancelled _, _ -> ()
        | other -> failwith $"取り消しとして保存するはずでした: %A{other}"
    | other -> failwith $"取り消すはずでした: %A{other}"

[<Fact>]
let ``確定済みの注文には反映せず_何も保存しない`` () =
    let pricedOrder = createPricedOrder ()
    let saved = ResizeArray()

    match run (applyWith (Some(Confirmed pricedOrder)) saved) (StockWasReserved pricedOrder.OrderId) with
    | Error(OrderAlreadyResolved _) -> Assert.Empty saved
    | other -> failwith $"反映しないはずでした: %A{other}"

[<Fact>]
let ``注文が見つからなければエラー`` () =
    let pricedOrder = createPricedOrder ()

    match run (applyWith None (ResizeArray())) (StockWasReserved pricedOrder.OrderId) with
    | Error(OrderNotFound _) -> ()
    | other -> failwith $"見つからないはずでした: %A{other}"
