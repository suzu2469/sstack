module OrderTaking.Tests.CrossContextFlowTests

open Xunit
open Messaging
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Infrastructure
open Inventory.Infrastructure

// ルール15: 注文 → 在庫 → 注文 の流れを、アウトボックスとイベントで結果整合させるテスト。
// 実際の組み立て（compose）を使い、アウトボックスの配信だけをテストから手で進める。

type private TestSystem =
    { Ordering: OrderingModule.OrderingServices
      Inventory: InventoryModule.InventoryServices }

    member this.Outboxes = [ this.Ordering.Outbox; this.Inventory.Outbox ]
    member this.Handlers = this.Ordering.Handlers @ this.Inventory.Handlers

let private createSystem () : TestSystem =
    let catalog = Catalog.Infrastructure.CatalogModule.compose ()

    { Ordering = OrderingModule.compose catalog.Queries ignore
      Inventory = InventoryModule.compose ignore }

let private placeOrder (system: TestSystem) orderId productCode quantity =
    let address =
        { UnvalidatedAddress.AddressLine1 = "千代田1-1"
          AddressLine2 = null
          City = "千代田区"
          ZipCode = "100-0001" }

    let order =
        { UnvalidatedOrder.OrderId = orderId
          CustomerInfo =
            { UnvalidatedCustomerInfo.FirstName = "太郎"
              LastName = "山田"
              EmailAddress = "taro@example.com" }
          ShippingAddress = address
          BillingAddress = address
          Lines =
            [ { UnvalidatedOrderLine.OrderLineId = "LINE-1"
                ProductCode = productCode
                Quantity = quantity } ] }

    match system.Ordering.PlaceOrder order |> Async.RunSynchronously with
    | Ok _ -> ()
    | Error error -> failwith $"注文に失敗しました: %A{error}"

// 新しいイベントがなくなるまで配信する（本番では OutboxRelayService が定期的に行う）
let private dispatchAll (system: TestSystem) =
    OutboxRelay.dispatchAll system.Outboxes system.Handlers |> Async.RunSynchronously

let private orderOf (system: TestSystem) orderId =
    match system.Ordering.Database.TryFindOrder orderId with
    | Some state -> state
    | None -> failwith $"注文 {orderId} が見つかりません"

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

[<Fact>]
let ``在庫が足りなければ注文は取り消され_在庫は減らない`` () =
    let system = createSystem ()
    placeOrder system "ORDER-2" "W5678" 10m // 在庫は 5

    dispatchAll system

    match orderOf system "ORDER-2" with
    | Cancelled(_, shortProducts) ->
        Assert.Equal<string list>([ "W5678" ], shortProducts |> List.map ProductCode.value)
    | other -> failwith $"取り消されるはずでした: %A{other}"

    Assert.Equal(5m, system.Inventory.Database.AvailableOf "W5678")

[<Fact>]
let ``同じイベントが2回届いても在庫は1回しか減らない`` () =
    let system = createSystem ()
    placeOrder system "ORDER-3" "W1234" 3m

    let orderPlaced =
        system.Ordering.Outbox.GetPending()
        |> List.find (fun message -> message.Payload :? Ordering.Contracts.OrderPlacedDto)

    dispatchAll system

    // 同じメッセージをもう一度配信する（少なくとも1回の配信では起こりうる）
    for handler in system.Handlers |> List.filter (fun h -> h.CanHandle orderPlaced.Payload) do
        handler.Handle orderPlaced |> Async.RunSynchronously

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

[<Fact>]
let ``確認メールはコミットの後にOrderPlacedを受けて1回だけ送られる`` () =
    let system = createSystem ()
    placeOrder system "ORDER-6" "W1234" 1m
    Assert.False(system.Ordering.Database.IsAcknowledged "ORDER-6") // 注文の受付ではまだ送らない

    let orderPlaced =
        system.Ordering.Outbox.GetPending()
        |> List.find (fun message -> message.Payload :? Ordering.Contracts.OrderPlacedDto)

    dispatchAll system
    Assert.True(system.Ordering.Database.IsAcknowledged "ORDER-6")

    // 同じ OrderPlaced がもう一度届いても、送ったかどうかの記録を見て2回目は送らない
    //（送っていれば、送ったことを知らせる OrderAcknowledgmentSentDto がアウトボックスに増える）
    for handler in system.Handlers |> List.filter (fun h -> h.CanHandle orderPlaced.Payload) do
        handler.Handle orderPlaced |> Async.RunSynchronously

    Assert.DoesNotContain(
        system.Ordering.Outbox.GetPending(),
        fun message -> message.Payload :? Ordering.Contracts.OrderAcknowledgmentSentDto
    )
