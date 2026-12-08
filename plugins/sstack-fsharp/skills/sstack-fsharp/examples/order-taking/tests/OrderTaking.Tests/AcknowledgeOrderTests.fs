module OrderTaking.Tests.AcknowledgeOrderTests

open Xunit
open SharedKernel
open Ordering.Domain.Common
open Ordering.Domain.AcknowledgeOrder

// 確認メールのワークフローのテスト。読み込み・送信・保存の依存は関数なので、記録して確かめる。
// 「仕様:」のコメントは、同じ場合を書いた形式仕様（docs/workflows/acknowledge-order.qnt）のシナリオ（run）。

let private orFail result =
    match result with
    | Ok value -> value
    | Error error -> failwith $"テストデータが不正です: %A{error}"

let private pricedOrder: PricedOrder =
    let address: Address =
        { Address.AddressLine1 = String50.create "AddressLine1" "千代田1-1" |> orFail
          AddressLine2 = None
          City = String50.create "City" "千代田区" |> orFail
          ZipCode = ZipCode.create "ZipCode" "100-0001" |> orFail }

    // 受け付けた注文は明細が1つ以上ある（PlaceOrder が明細のない注文を受け付けないため）
    let productCode = ProductCode.create "ProductCode" "W1234" |> orFail

    let line: PricedOrderLine =
        { PricedOrderLine.OrderLineId = OrderLineId.create "OrderLineId" "LINE-1" |> orFail
          ProductCode = productCode
          Quantity = OrderQuantity.create "Quantity" productCode 2m |> orFail
          LinePrice = Price.create "LinePrice" 20m |> orFail }

    { PricedOrder.OrderId = OrderId.create "OrderId" "ORDER-1" |> orFail
      CustomerInfo =
        { CustomerInfo.Name =
            { PersonalName.FirstName = String50.create "FirstName" "太郎" |> orFail
              LastName = String50.create "LastName" "山田" |> orFail }
          EmailAddress = EmailAddress.create "EmailAddress" "taro@example.com" |> orFail }
      ShippingAddress = address
      BillingAddress = address
      AmountToBill = BillingAmount.create "BillingAmount" 20m |> orFail
      Lines = NonEmptyList.create line [] }

let private run
    (state: OrderState option)
    (alreadyAcknowledged: bool)
    (sendResult: SendResult)
    (sent: ResizeArray<string>)
    (saved: ResizeArray<OrderAcknowledgmentSent>)
    =
    let workflow =
        Implementation.acknowledgeOrder
            (fun _ -> async { return state })
            (fun _ -> async { return alreadyAcknowledged })
            (fun _ -> HtmlString "<p>ありがとうございます</p>")
            (fun acknowledgment ->
                async {
                    sent.Add(EmailAddress.value acknowledgment.EmailAddress)
                    return sendResult
                })
            (fun acknowledgment -> async { saved.Add acknowledgment })

    workflow { AcknowledgeOrderCommand.OrderId = pricedOrder.OrderId } |> Async.RunSynchronously

// 仕様: placedOrderGetsMailTest
[<Fact>]
let ``受け付けた注文に確認メールを送り_送ったことを保存する`` () =
    let sent = ResizeArray()
    let saved = ResizeArray()

    match run (Some(PendingStock pricedOrder)) false Sent sent saved with
    | Ok(AcknowledgeOrderResult.AcknowledgmentSent _) ->
        Assert.Equal<string list>([ "taro@example.com" ], List.ofSeq sent)
        Assert.Single saved |> ignore
    | other -> failwith $"送るはずでした: %A{other}"

// 仕様: alreadyAcknowledgedOrderGetsNoSecondMailTest
[<Fact>]
let ``すでに送ってあればもう一度は送らない`` () =
    let sent = ResizeArray()
    let saved = ResizeArray()

    match run (Some(Confirmed pricedOrder)) true Sent sent saved with
    | Ok AcknowledgeOrderResult.AlreadyAcknowledged ->
        Assert.Empty sent
        Assert.Empty saved
    | other -> failwith $"送らないはずでした: %A{other}"

// 仕様: refusedMailRecordsNothingTest
[<Fact>]
let ``送信サービスが受け付けなければ送ったことは保存しない_送り直して受け付けられたら送って記録する`` () =
    let sent = ResizeArray()
    let saved = ResizeArray()

    match run (Some(PendingStock pricedOrder)) false NotSent sent saved with
    | Ok AcknowledgeOrderResult.NotSent -> Assert.Empty saved
    | other -> failwith $"送れなかったはずでした: %A{other}"

    // 送り直し（OrderPlaced がもう一度届く）。送ったことは記録されていないので、もう一度送る
    match run (Some(PendingStock pricedOrder)) false Sent sent saved with
    | Ok(AcknowledgeOrderResult.AcknowledgmentSent _) ->
        Assert.Equal(2, sent.Count) // 1回目は送信サービスが受け付けなかった
        Assert.Single saved |> ignore
    | other -> failwith $"送るはずでした: %A{other}"

// 仕様: unknownOrderIsNotFoundTest
[<Fact>]
let ``注文が見つからなければエラー`` () =
    let sent = ResizeArray()

    match run None false Sent sent (ResizeArray()) with
    | Error(AcknowledgeOrderError.OrderNotFound _) -> Assert.Empty sent
    | other -> failwith $"見つからないはずでした: %A{other}"
