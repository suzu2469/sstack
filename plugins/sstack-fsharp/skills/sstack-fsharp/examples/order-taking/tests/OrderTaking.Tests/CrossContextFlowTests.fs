module OrderTaking.Tests.CrossContextFlowTests

open Xunit
open Messaging
open Ordering.Contracts
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Domain.AcknowledgeOrder
open Ordering.Infrastructure
open Inventory.Infrastructure

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の組み立て（compose）を使い、アウトボックスの配信だけをテストから手で進める。
// 「仕様:」のコメントは、同じ場合を書いた形式仕様（docs/workflows/event-flow.qnt）のシナリオ（run）。

/// 送信サービスの代わり。受け付けるかを切り替えられ、受け付けたメールの文面を記録する
type private MailService =
    { mutable Accepts: bool
      Letters: ResizeArray<string> }

    member this.Send: SendOrderAcknowledgment =
        fun acknowledgment ->
            async {
                if this.Accepts then
                    let (HtmlString letter) = acknowledgment.Letter
                    this.Letters.Add letter
                    return Sent
                else
                    return NotSent
            }

let private mailService accepts = { Accepts = accepts; Letters = ResizeArray() }

type private TestSystem =
    { Ordering: OrderingModule.OrderingServices
      Inventory: InventoryModule.InventoryServices }

    member this.Outboxes = [ this.Ordering.Outbox; this.Inventory.Outbox ]
    member this.Handlers = this.Ordering.Handlers @ this.Inventory.Handlers

let private createSystemWith (sendAcknowledgment: SendOrderAcknowledgment) : TestSystem =
    let catalog = Catalog.Infrastructure.CatalogModule.compose ()

    { Ordering = OrderingModule.compose catalog.Queries sendAcknowledgment ignore
      Inventory = InventoryModule.compose ignore }

let private createSystem () : TestSystem = createSystemWith FakeEmailService.send

let private createOrder orderId (lines: UnvalidatedOrderLine list) : UnvalidatedOrder =
    let address =
        { UnvalidatedAddress.AddressLine1 = "千代田1-1"
          AddressLine2 = null
          City = "千代田区"
          ZipCode = "100-0001" }

    { UnvalidatedOrder.OrderId = orderId
      CustomerInfo =
        { UnvalidatedCustomerInfo.FirstName = "太郎"
          LastName = "山田"
          EmailAddress = "taro@example.com" }
      ShippingAddress = address
      BillingAddress = address
      Lines = lines }

let private placeOrder (system: TestSystem) orderId productCode quantity =
    let line =
        { UnvalidatedOrderLine.OrderLineId = "LINE-1"
          ProductCode = productCode
          Quantity = quantity }

    match system.Ordering.PlaceOrder(createOrder orderId [ line ]) |> Async.RunSynchronously with
    | Ok _ -> ()
    | Error error -> failwith $"注文に失敗しました: %A{error}"

// 新しいイベントがなくなるまで配信する（本番では OutboxRelayService が定期的に行う）。
// 送り直しを頼み続けるメッセージがあっても止まるはずなので、止まらなければ時間切れで失敗させる
let private dispatchAll (system: TestSystem) =
    Async.RunSynchronously(OutboxRelay.dispatchAll system.Outboxes system.Handlers, 10000)

// 1回だけ配信する（配信済みでないメッセージを1件ずつ、受け取るハンドラーすべてに渡す）。配信済みにした数を返す
let private dispatchOnce (system: TestSystem) =
    OutboxRelay.dispatchPending system.Outboxes system.Handlers |> Async.RunSynchronously

let private pendingOf<'TEvent> (outbox: OutboxSource) =
    outbox.GetPending() |> List.filter (fun message -> message.Payload :? 'TEvent)

let private orderOf (system: TestSystem) orderId =
    match system.Ordering.Database.TryFindOrder orderId with
    | Some state -> state
    | None -> failwith $"注文 {orderId} が見つかりません"

// 仕様: orderIsReservedConfirmedAndAcknowledgedTest
[<Fact>]
let ``注文した直後は引き当て待ちで_在庫が引き当てられると確定する`` () =
    let system = createSystem ()
    placeOrder system "ORDER-1" "W1234" 3m

    match orderOf system "ORDER-1" with
    | PendingStock _ -> ()
    | other -> failwith $"引き当て待ちのはずでした: %A{other}"

    dispatchAll system

    match orderOf system "ORDER-1" with
    | Confirmed _ -> ()
    | other -> failwith $"確定するはずでした: %A{other}"

    Assert.Equal(97m, system.Inventory.Database.AvailableOf "W1234")
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-1")
    // どちらのアウトボックスのメッセージも、すべて配信済みになる
    Assert.Empty(system.Ordering.Outbox.GetPending())
    Assert.Empty(system.Inventory.Outbox.GetPending())

// 仕様: shortStockCancelsOrderAndKeepsStockTest、cancelledOrderStillGetsMailTest
[<Fact>]
let ``在庫が足りなければ注文は取り消され_在庫は減らない_確認メールは送る`` () =
    let system = createSystem ()
    placeOrder system "ORDER-2" "W5678" 10m // 在庫は 5

    dispatchAll system

    match orderOf system "ORDER-2" with
    | Cancelled(_, shortProducts) ->
        Assert.Equal<string list>([ "W5678" ], shortProducts |> List.map ProductCode.value)
    | other -> failwith $"取り消されるはずでした: %A{other}"

    Assert.Equal(5m, system.Inventory.Database.AvailableOf "W5678")
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-2") // 取り消した注文にも、確認メールは送る

// 仕様: emptyOrderIsNotPlacedTest
[<Fact>]
let ``明細のない注文は受け付けず_OrderPlacedは出ない`` () =
    let system = createSystem ()

    match system.Ordering.PlaceOrder(createOrder "ORDER-9" []) |> Async.RunSynchronously with
    | Error(Validation error) -> Assert.Equal("Lines", error.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

    Assert.True(system.Ordering.Database.TryFindOrder "ORDER-9" |> Option.isNone)
    Assert.Empty(system.Ordering.Outbox.GetPending())

// 仕様: duplicateOrderPlacedReducesStockOnceTest
[<Fact>]
let ``同じイベントが2回届いても在庫は1回しか減らない`` () =
    let system = createSystem ()
    placeOrder system "ORDER-3" "W1234" 3m

    let orderPlaced = pendingOf<OrderPlacedDto> system.Ordering.Outbox |> List.exactlyOne

    dispatchAll system

    // 同じメッセージをもう一度配信する（少なくとも1回の配信では起こりうる）
    for handler in system.Handlers |> List.filter (fun h -> h.CanHandle orderPlaced.Payload) do
        handler.Handle orderPlaced |> Async.RunSynchronously |> ignore

    dispatchAll system

    Assert.Equal(97m, system.Inventory.Database.AvailableOf "W1234")

    match orderOf system "ORDER-3" with
    | Confirmed _ -> ()
    | other -> failwith $"確定のままのはずでした: %A{other}"

[<Fact>]
let ``ワークフローの保存で障害が起きたら_処理済みの記録も取り消され_もう一度配信される`` () =
    let system = createSystem ()
    placeOrder system "ORDER-5" "W1234" 2m

    // 注文側の「確定の保存」だけが失敗するハンドラーを、本物と同じ部品で組み立てる
    let failingSave: Ordering.Domain.ApplyStockReservation.SaveResolvedOrder =
        fun _ _ -> async { return failwith "一時的な障害" }

    let failingHandlers =
        StockReservationHandlers.create
            system.Ordering.Database
            (fun tx ->
                Ordering.Domain.ApplyStockReservation.Implementation.applyStockReservation (OrderStorage.findOrder tx) failingSave)
            ignore

    let flaky = system.Inventory.Handlers @ failingHandlers

    let threw =
        try
            OutboxRelay.dispatchAll system.Outboxes flaky |> Async.RunSynchronously
            false
        with _ ->
            true

    Assert.True(threw, "保存の失敗は例外で伝わるはずでした")

    match orderOf system "ORDER-5" with
    | PendingStock _ -> ()
    | other -> failwith $"引き当て待ちのままのはずでした: %A{other}"

    dispatchAll system // 障害が直ったあとの配信。処理済みになっていないので、もう一度処理される

    Assert.Equal(98m, system.Inventory.Database.AvailableOf "W1234")

    match orderOf system "ORDER-5" with
    | Confirmed _ -> ()
    | other -> failwith $"確定のはずでした: %A{other}"

// 仕様: redeliveredOrderPlacedSendsNoSecondMailTest
[<Fact>]
let ``確認メールはコミットの後にOrderPlacedを受けて1回だけ送られる`` () =
    let mail = mailService true
    let system = createSystemWith mail.Send
    placeOrder system "ORDER-6" "W1234" 1m
    Assert.False(system.Ordering.Database.IsAcknowledged "ORDER-6") // 注文の受付ではまだ送らない
    Assert.Empty mail.Letters

    let orderPlaced = pendingOf<OrderPlacedDto> system.Ordering.Outbox |> List.exactlyOne

    dispatchAll system
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-6")

    // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
    //（送っていれば、送ったことを知らせる OrderAcknowledgmentSentDto がアウトボックスに増える）
    for handler in system.Handlers |> List.filter (fun h -> h.CanHandle orderPlaced.Payload) do
        handler.Handle orderPlaced |> Async.RunSynchronously |> ignore

    Assert.Empty(pendingOf<OrderAcknowledgmentSentDto> system.Ordering.Outbox)
    Assert.Equal(1, mail.Letters.Count)

// 仕様: refusedMailIsRetriedUntilSentTest
[<Fact>]
let ``送信サービスが受け付けなければOrderPlacedは配信済みにならず_次の配信で送り直す`` () =
    let mail = mailService false
    let system = createSystemWith mail.Send
    placeOrder system "ORDER-7" "W1234" 3m // 注文のアウトボックスは OrderPlaced、BillableOrderPlaced

    // 1回目の配信: 確認メールのハンドラーは何も記録せず「あとで送り直す」と答える。
    // 配信済みになるのは、後ろの BillableOrderPlaced と、在庫の StockReserved の2件（OrderPlaced は数えない）
    Assert.Equal(2, dispatchOnce system)

    Assert.Empty mail.Letters
    Assert.False(system.Ordering.Database.IsAcknowledged "ORDER-7")
    Assert.Empty(pendingOf<OrderAcknowledgmentSentDto> system.Ordering.Outbox)
    Assert.Single(pendingOf<OrderPlacedDto> system.Ordering.Outbox) |> ignore // 配信済みにならない
    Assert.Empty(pendingOf<BillableOrderPlacedDto> system.Ordering.Outbox) // 後ろのメッセージは止めない

    // OrderPlaced は在庫の引き当てにも届いている。在庫の結果も同じ回に配信され、注文は確定する
    Assert.Equal(97m, system.Inventory.Database.AvailableOf "W1234")

    match orderOf system "ORDER-7" with
    | Confirmed _ -> ()
    | other -> failwith $"確定するはずでした: %A{other}"

    // 2回目の配信: 同じ OrderPlaced がもう一度届く。在庫の引き当ては処理済みとして捨て、確認メールは送って記録する
    mail.Accepts <- true
    dispatchOnce system |> ignore

    Assert.Equal(1, mail.Letters.Count)
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-7")
    Assert.Empty(pendingOf<OrderPlacedDto> system.Ordering.Outbox) // 今度は配信済みになる
    Assert.Single(pendingOf<OrderAcknowledgmentSentDto> system.Ordering.Outbox) |> ignore
    Assert.Equal(97m, system.Inventory.Database.AvailableOf "W1234") // 在庫は1回しか減らない

    dispatchAll system
    Assert.Equal(1, mail.Letters.Count)

[<Fact>]
let ``送信サービスが受け付けないままでも_配信の繰り返しは止まり_OrderPlacedは配信待ちのまま残る`` () =
    let system = createSystemWith (mailService false).Send
    placeOrder system "ORDER-8" "W1234" 1m

    // 送り直しを待つメッセージは配信済みの数に入れないので、繰り返しはここで止まる（止まらなければ時間切れで失敗する）
    dispatchAll system

    Assert.Single(pendingOf<OrderPlacedDto> system.Ordering.Outbox) |> ignore
    Assert.Equal(0, dispatchOnce system) // 残っているのは、送り直しを待つ OrderPlaced だけ
    Assert.False(system.Ordering.Database.IsAcknowledged "ORDER-8")

    match orderOf system "ORDER-8" with
    | Confirmed _ -> () // ほかの流れ（在庫の引き当て → 確定）は止まらない
    | other -> failwith $"確定するはずでした: %A{other}"

// 仕様: crashBetweenSendAndRecordSendsSecondMailTest
[<Fact>]
let ``送信と記録の間で落ちると_もう一度届いたときに確認メールが2回送られ_記録は1つだけ残る`` () =
    let mail = mailService true
    let system = createSystemWith mail.Send
    placeOrder system "ORDER-10" "W1234" 1m

    // 送信の後、記録の前に落ちる確認メールのハンドラーを、本物と同じ部品で組み立てる
    let crashingAcknowledgment =
        AcknowledgmentHandler.create
            (Ordering.Domain.AcknowledgeOrder.Implementation.acknowledgeOrder
                (OrderStorage.findCommittedOrder system.Ordering.Database)
                (OrderStorage.wasAcknowledged system.Ordering.Database)
                (fun _ -> HtmlString "<p>ご注文 ORDER-10 を承りました。</p>")
                mail.Send
                (fun _ -> async { return failwith "送信の後、記録の前に落ちた" }))
            ignore

    let threw =
        try
            OutboxRelay.dispatchPending [ system.Ordering.Outbox ] [ crashingAcknowledgment ]
            |> Async.RunSynchronously
            |> ignore

            false
        with _ ->
            true

    Assert.True(threw, "記録の失敗は例外で伝わるはずでした")
    Assert.Equal(1, mail.Letters.Count)
    Assert.False(system.Ordering.Database.IsAcknowledged "ORDER-10")
    Assert.Single(pendingOf<OrderPlacedDto> system.Ordering.Outbox) |> ignore // 配信済みにならない

    // 次の配信で同じ OrderPlaced がもう一度届く。送ったことが記録されていないので、もう一度送る
    dispatchOnce system |> ignore

    Assert.Equal(2, mail.Letters.Count)
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-10")
    Assert.Single(pendingOf<OrderAcknowledgmentSentDto> system.Ordering.Outbox) |> ignore
