module OrderTaking.Tests.PlaceOrderTests

open Xunit
open SharedKernel
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder

// 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる。
// 保存の依存も関数なので、保存された内容を記録して確かめる。
// 「仕様:」のコメントは、同じ場合を書いた形式仕様（docs/workflows/place-order.qnt）のシナリオ（run）。

let private addressExists: CheckAddressExists =
    fun address -> async { return Ok(CheckedAddress address) }

let private addressNotFound: CheckAddressExists =
    fun _ -> async { return Error AddressNotFound }

let private placeOrderWith
    productExists
    (checkAddressExists: CheckAddressExists)
    unitPrice
    (savePlacedOrder: SavePlacedOrder)
    : PlaceOrderWorkflow =
    Implementation.placeOrder
        (fun _ -> productExists)
        checkAddressExists
        (fun _ ->
            match Price.create "Price" unitPrice with
            | Ok price -> price
            | Error error -> failwith $"テストの単価が不正です: {error}")
        savePlacedOrder

let private createWorkflowWith productExists unitPrice (savePlacedOrder: SavePlacedOrder) : PlaceOrderWorkflow =
    placeOrderWith productExists addressExists unitPrice savePlacedOrder

let private recordTo (saved: ResizeArray<OrderState * PlaceOrderEvent list>) : SavePlacedOrder =
    fun order events -> async { saved.Add((order, events)) }

let private createWorkflow productExists unitPrice : PlaceOrderWorkflow =
    createWorkflowWith productExists unitPrice (recordTo (ResizeArray()))

let private address =
    { UnvalidatedAddress.AddressLine1 = "千代田1-1"
      AddressLine2 = null
      City = "千代田区"
      ZipCode = "100-0001" }

let private orderLine lineId productCode quantity : UnvalidatedOrderLine =
    { UnvalidatedOrderLine.OrderLineId = lineId
      ProductCode = productCode
      Quantity = quantity }

let private createOrder email productCode quantity =
    { UnvalidatedOrder.OrderId = "ORDER-001"
      CustomerInfo =
        { UnvalidatedCustomerInfo.FirstName = "太郎"
          LastName = "山田"
          EmailAddress = email }
      ShippingAddress = address
      BillingAddress = address
      Lines = [ orderLine "LINE-1" productCode quantity ] }

let private run workflow order = workflow order |> Async.RunSynchronously

let private isOrderPlaced domainEvent =
    match domainEvent with
    | OrderPlaced _ -> true
    | BillableOrderPlaced _ -> false

let private isBillable domainEvent =
    match domainEvent with
    | BillableOrderPlaced _ -> true
    | OrderPlaced _ -> false

[<Fact>]
let ``正しい注文ならイベントが2つ発行される_確認メールは別のワークフローが送る`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 2m) with
    | Ok events ->
        Assert.Equal(2, List.length events)
        Assert.True(List.exists isOrderPlaced events)
        Assert.True(List.exists isBillable events)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``請求額は単価と数量から計算される`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 3m) with
    | Ok(OrderPlaced order :: _) ->
        Assert.Equal(30m, BillingAmount.value order.AmountToBill)
        let line = order.Lines |> NonEmptyList.toList |> Assert.Single
        Assert.Equal(30m, Price.value line.LinePrice)
    | other -> failwith $"最初のイベントは OrderPlaced のはずでした: %A{other}"

[<Fact>]
let ``メールアドレスが不正なら検証エラー`` () =
    match run (createWorkflow true 10m) (createOrder "not-an-email" "W1234" 2m) with
    | Error(Validation error) -> Assert.Equal("EmailAddress", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: unknownProductSavesNothingTest
[<Fact>]
let ``存在しない製品なら検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()

    match run (createWorkflowWith false 10m (recordTo saved)) (createOrder "taro@example.com" "W1234" 2m) with
    | Error(Validation error) ->
        Assert.Equal("ProductCode", error.FieldName)
        Assert.Empty saved
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: unknownAddressIsValidationErrorTest
[<Fact>]
let ``住所が実在しなければ検証エラー`` () =
    let saved = ResizeArray()

    match run (placeOrderWith true addressNotFound 10m (recordTo saved)) (createOrder "taro@example.com" "W1234" 2m) with
    | Error(Validation error) ->
        Assert.Equal("Address", error.FieldName)
        Assert.Empty saved
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: orderWithoutLinesSavesNothingTest
[<Fact>]
let ``明細が1つもない注文は検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()
    let order = { (createOrder "taro@example.com" "W1234" 2m) with Lines = [] }

    match run (createWorkflowWith true 10m (recordTo saved)) order with
    | Error(Validation error) ->
        Assert.Equal("Lines", error.FieldName)
        Assert.Empty saved
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 文書の ValidateOrder の順番: 住所を確かめてから、明細が1つ以上あるかを確かめる
[<Fact>]
let ``明細の有無より先に住所を確かめる`` () =
    let order = { (createOrder "taro@example.com" "W1234" 2m) with Lines = [] }

    match run (placeOrderWith true addressNotFound 10m (recordTo (ResizeArray()))) order with
    | Error(Validation error) -> Assert.Equal("Address", error.FieldName)
    | other -> failwith $"住所の検証エラーになるはずでした: %A{other}"

[<Fact>]
let ``ウィジェットの数量が小数なら検証エラー`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 1.5m) with
    | Error(Validation error) -> Assert.Equal("Quantity", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: gizmoUnderMinimumWeightIsValidationErrorTest
[<Fact>]
let ``ギズモの重さが005kg未満なら検証エラー`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "G123" 0.04m) with
    | Error(Validation error) -> Assert.Equal("Quantity", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: linePriceOverLimitIsPricingErrorTest
[<Fact>]
let ``明細金額が上限を超えたら価格計算エラーで_何も保存しない`` () =
    let saved = ResizeArray()

    match run (createWorkflowWith true 500m (recordTo saved)) (createOrder "taro@example.com" "W1234" 3m) with
    | Error(Pricing _) -> Assert.Empty saved
    | other -> failwith $"価格計算エラーになるはずでした: %A{other}"

// 仕様: billingAmountOverLimitIsPricingErrorTest
[<Fact>]
let ``請求額が上限を超えたら価格計算エラーで_何も保存しない`` () =
    let saved = ResizeArray()

    // ギズモ 100kg × 単価 10 = 明細金額 1000（上限ちょうど）を 11 行 → 請求額 11000（上限 10000 を超える）
    let order =
        { (createOrder "taro@example.com" "G123" 100m) with
            Lines = [ for i in 1..11 -> orderLine $"LINE-{i}" "G123" 100m ] }

    match run (createWorkflowWith true 10m (recordTo saved)) order with
    | Error(Pricing _) -> Assert.Empty saved
    | other -> failwith $"価格計算エラーになるはずでした: %A{other}"

// 仕様: zeroAmountOrderHasNoBillableEventTest
[<Fact>]
let ``請求額が0ならBillableOrderPlacedは出さない`` () =
    match run (createWorkflow true 0m) (createOrder "taro@example.com" "W1234" 1m) with
    | Ok events ->
        Assert.True(List.forall isOrderPlaced events)
        Assert.Single events |> ignore
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: validOrderIsPlacedTest
[<Fact>]
let ``受け付けた注文は引き当て待ちとして_他に知らせるイベントと一緒に保存される`` () =
    let saved = ResizeArray()

    match run (createWorkflowWith true 10m (recordTo saved)) (createOrder "taro@example.com" "W1234" 2m) with
    | Ok _ ->
        let order, events = Assert.Single saved

        match order with
        | PendingStock _ -> ()
        | other -> failwith $"引き当て待ちのはずでした: %A{other}"

        Assert.Equal(2, List.length events)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``検証エラーなら何も保存しない`` () =
    let saved = ResizeArray()

    run (createWorkflowWith true 10m (recordTo saved)) (createOrder "not-an-email" "W1234" 2m) |> ignore

    Assert.Empty saved

[<Fact>]
let ``保存に失敗したらインフラの障害として例外で伝わる`` () =
    let failingSave: SavePlacedOrder = fun _ _ -> async { return failwith "DB に接続できません" }

    let threw =
        try
            run (createWorkflowWith true 10m failingSave) (createOrder "taro@example.com" "W1234" 2m) |> ignore
            false
        with _ ->
            true

    Assert.True(threw, "保存の失敗は例外で伝わるはずでした")
