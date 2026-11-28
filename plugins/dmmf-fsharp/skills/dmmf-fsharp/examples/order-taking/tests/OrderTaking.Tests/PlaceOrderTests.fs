module OrderTaking.Tests.PlaceOrderTests

open Xunit
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder

// 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる。
// 保存の依存も関数なので、保存された内容を記録して確かめる。
let private createWorkflowWith
    productExists
    unitPrice
    (sent: ResizeArray<string>)
    (savePlacedOrder: SavePlacedOrder)
    : PlaceOrderWorkflow =
    Implementation.placeOrder
        (fun _ -> productExists)
        (fun address -> async { return Ok(CheckedAddress address) })
        (fun _ ->
            match Price.create "Price" unitPrice with
            | Ok price -> price
            | Error error -> failwith $"テストの単価が不正です: {error}")
        (fun _ -> HtmlString "<p>ありがとうございます</p>")
        (fun acknowledgment ->
            async {
                sent.Add(EmailAddress.value acknowledgment.EmailAddress)
                return Sent
            })
        savePlacedOrder

let private recordTo (saved: ResizeArray<OrderState * PlaceOrderEvent list>) : SavePlacedOrder =
    fun order events -> async { saved.Add((order, events)) }

let private createWorkflow productExists unitPrice : PlaceOrderWorkflow =
    createWorkflowWith productExists unitPrice (ResizeArray()) (recordTo (ResizeArray()))

let private address =
    { UnvalidatedAddress.AddressLine1 = "千代田1-1"
      AddressLine2 = null
      City = "千代田区"
      ZipCode = "100-0001" }

let private createOrder email productCode quantity =
    { UnvalidatedOrder.OrderId = "ORDER-001"
      CustomerInfo =
        { UnvalidatedCustomerInfo.FirstName = "太郎"
          LastName = "山田"
          EmailAddress = email }
      ShippingAddress = address
      BillingAddress = address
      Lines =
        [ { UnvalidatedOrderLine.OrderLineId = "LINE-1"
            ProductCode = productCode
            Quantity = quantity } ] }

let private run workflow order = workflow order |> Async.RunSynchronously

let private isOrderPlaced domainEvent =
    match domainEvent with
    | OrderPlaced _ -> true
    | BillableOrderPlaced _
    | AcknowledgmentSent _ -> false

let private isBillable domainEvent =
    match domainEvent with
    | BillableOrderPlaced _ -> true
    | OrderPlaced _
    | AcknowledgmentSent _ -> false

let private isAcknowledgment domainEvent =
    match domainEvent with
    | AcknowledgmentSent _ -> true
    | OrderPlaced _
    | BillableOrderPlaced _ -> false

[<Fact>]
let ``正しい注文ならイベントが3つ発行される`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 2m) with
    | Ok events ->
        Assert.Equal(3, List.length events)
        Assert.True(List.exists isOrderPlaced events)
        Assert.True(List.exists isBillable events)
        Assert.True(List.exists isAcknowledgment events)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``請求額は単価と数量から計算される`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 3m) with
    | Ok(OrderPlaced order :: _) -> Assert.Equal(30m, BillingAmount.value order.AmountToBill)
    | other -> failwith $"最初のイベントは OrderPlaced のはずでした: %A{other}"

[<Fact>]
let ``メールアドレスが不正なら検証エラー`` () =
    match run (createWorkflow true 10m) (createOrder "not-an-email" "W1234" 2m) with
    | Error(Validation error) -> Assert.Equal("EmailAddress", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

[<Fact>]
let ``存在しない製品なら検証エラー`` () =
    match run (createWorkflow false 10m) (createOrder "taro@example.com" "W1234" 2m) with
    | Error(Validation error) -> Assert.Equal("ProductCode", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

[<Fact>]
let ``ウィジェットの数量が小数なら検証エラー`` () =
    match run (createWorkflow true 10m) (createOrder "taro@example.com" "W1234" 1.5m) with
    | Error(Validation error) -> Assert.Equal("Quantity", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

[<Fact>]
let ``明細金額が上限を超えたら価格計算エラー`` () =
    match run (createWorkflow true 500m) (createOrder "taro@example.com" "W1234" 3m) with
    | Error(Pricing _) -> ()
    | other -> failwith $"価格計算エラーになるはずでした: %A{other}"

[<Fact>]
let ``受け付けた注文は引き当て待ちとして_他に知らせるイベントと一緒に保存される`` () =
    let saved = ResizeArray()

    match run (createWorkflowWith true 10m (ResizeArray()) (recordTo saved)) (createOrder "taro@example.com" "W1234" 2m) with
    | Ok _ ->
        let order, events = Assert.Single saved

        match order with
        | PendingStock _ -> ()
        | other -> failwith $"引き当て待ちのはずでした: %A{other}"

        // 確認メールの送信は保存の後なので、保存するイベントには含まれない
        Assert.Equal(2, List.length events)
        Assert.False(List.exists isAcknowledgment events)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``検証エラーなら何も保存せず_確認メールも送らない`` () =
    let saved = ResizeArray()
    let sent = ResizeArray()

    run (createWorkflowWith true 10m sent (recordTo saved)) (createOrder "not-an-email" "W1234" 2m) |> ignore

    Assert.Empty saved
    Assert.Empty sent

[<Fact>]
let ``保存に失敗したら確認メールを送らない`` () =
    let sent = ResizeArray()
    let failingSave: SavePlacedOrder = fun _ _ -> async { return failwith "DB に接続できません" }

    let threw =
        try
            run (createWorkflowWith true 10m sent failingSave) (createOrder "taro@example.com" "W1234" 2m) |> ignore
            false
        with _ ->
            true

    Assert.True(threw, "保存の失敗は例外で伝わるはずでした")
    Assert.Empty sent
