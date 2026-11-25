module OrderTaking.Tests.PlaceOrderTests

open Xunit
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder

// 依存は関数なので、モックライブラリなしでラムダを渡すだけでテストできる
let private createWorkflow productExists unitPrice : PlaceOrderWorkflow =
    Implementation.placeOrder
        (fun _ -> productExists)
        (fun address -> async { return Ok(CheckedAddress address) })
        (fun _ ->
            match Price.create "Price" unitPrice with
            | Ok price -> price
            | Error error -> failwith $"テストの単価が不正です: {error}")
        (fun _ -> HtmlString "<p>ありがとうございます</p>")
        (fun _ -> async { return Sent })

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
