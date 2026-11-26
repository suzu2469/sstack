# ドメインをまたぐ更新（ルール15）

1つのリクエストで、複数のコンテキストのデータを更新したくなったときの扱い方。
基本は「**1つのトランザクションで更新するのは1つのコンテキストだけ**。ほかのコンテキストへは**イベントで伝え、少し遅れて整合させる**（結果整合）」。
実物は `examples/order-taking/`（注文 → 在庫の引き当て → 注文の確定 or 取り消し）。

## 判断の流れ

| 状況 | 作り方 |
|---|---|
| 少し遅れて整合すれば業務上問題ない（ほとんどの場合） | **① イベント＋アウトボックス**（基本） |
| 同じ DB で、同時に更新しないと業務が成り立たない | **② プロセス層で1つのトランザクションにまとめる**（例外） |
| DB やサービスが分かれていて、失敗したら元に戻す必要がある | **③ サガ（補償処理）**（①に「取り消し」の流れを足す） |
| 2つのコンテキストを、いつも同時に更新したくなる | **境界の引き方を見直す**（実は1つのコンテキストかもしれない） |

「同時でないと困るか」は、遅れている間の状態を業務として説明できるかで判断する。
例えば「注文は受け付けたが、在庫はまだ確認中」は、多くの業務で説明できる（画面に「確認中」と出せばよい）。

## ① イベント＋アウトボックス（基本）

```
注文コンテキスト                                   在庫コンテキスト
──────────────────────────────                    ──────────────────────────────
POST /orders
  PlaceOrder（純粋）
  ┌ 1つのトランザクション ─────────┐
  │ 注文を保存（PendingStock）　│
  │ OrderPlaced をアウトボックスへ  │
  └──────────────────────────┘
                         ── OrderPlaced ──▶     OrderPlacedHandler
                                                   処理済みなら何もしない（冪等）
                                                   ReserveStock（純粋）
                                                   ┌ 1つのトランザクション ───────────┐
                                                   │ 在庫を減らす（引き当てたときだけ）│
                                                   │ StockReserved / Failed を記録     │
                                                   │ 処理済みのメッセージ ID を記録    │
                                                   └────────────────────────────┘
StockReserved/FailedHandler ◀── StockReserved / StockReservationFailed ──
  処理済みなら何もしない（冪等）
  ApplyStockReservation（純粋）
  ┌ 1つのトランザクション ─────────────────┐
  │ 注文を Confirmed / Cancelled に　　　　　　 │
  │ OrderConfirmed / Cancelled を記録         │
  │ 処理済みのメッセージ ID を記録            │
  └──────────────────────────────────┘
```

### 決まりごと

1. **ワークフローは純粋なまま。** イベントを返すだけで、保存も送信もしない。保存とアウトボックスへの記録は Infrastructure で行う（`OrderingModule.placeOrderAndSave`）。
2. **状態の保存とイベントの記録は、同じトランザクションで行う（アウトボックス）。** 「保存してから送信する」と、間でプロセスが落ちたときにイベントが失われる。「送信してから保存する」と、保存に失敗したのにイベントだけ届く。アウトボックス表に記録し、コミット後に別の処理（`OutboxRelay`）が配信する。
3. **イベントは少なくとも1回届く。受け取る側は冪等にする。** 配信は失敗すると繰り返すので、同じイベントが2回届くことがある。処理済みのメッセージ ID を、自分の状態の更新と同じトランザクションで記録し、2回目は何もしない（`OrderPlacedHandler`、`StockReservationHandlers`）。
4. **待っている間の状態を、業務上の正式な状態として型で表す（ルール4）。** `PendingStock` → `Confirmed` / `Cancelled`（`OrderState` の判別共用体）。「確定済みの注文に結果が届いた」もドメインのエラー（`OrderAlreadyResolved`）として表し、Infrastructure では処理済みにして何もしない。
5. **相手から届いた業務上の失敗は、エラーではなくイベントにする。** 「在庫が足りない」は在庫コンテキストにとって正常な結果なので、`StockReservationFailed` イベントとして返す。
6. **受け取ったイベントは、受け取る側の腐敗防止層で自分の言葉に変換する（ルール12）。** 在庫の `StockReservedDto` は、注文の `StockWasReserved` に変換してからワークフローに渡す（`InventoryAdapter`）。
7. **公開するイベントは Contracts に置く。** 受け取る側は送る側の Contracts だけを参照する。

```fsharp
// Ordering.Infrastructure/OrderingModule.fs — 保存とアウトボックスを1つのトランザクションで
let! result = placeOrder order

match result with
| Ok events ->
    database.Commit
        [ for domainEvent in events do
              match domainEvent with
              | OrderPlaced pricedOrder -> yield SaveOrder(PendingStock pricedOrder)
              | BillableOrderPlaced _
              | AcknowledgmentSent _ -> ()

              yield AddToOutbox((EventMapping.toContract domainEvent).Data) ]
| Error _ -> ()
```

```fsharp
// Inventory.Infrastructure/OrderPlacedHandler.fs — 冪等な受け取り
MessageHandler.forEvent<OrderPlacedDto> (fun messageId orderPlaced ->
    async {
        if not (database.IsProcessed messageId) then
            match reserveStock (toCommand orderPlaced) with   // 腐敗防止層で在庫の言葉に変換してから
            | Ok reserveEvent ->
                // 処理済みの記録も、在庫の減算・イベントの記録と同じトランザクションで
                database.Commit(MarkProcessed messageId :: toChanges reserveEvent)
            | Error error -> failwith ...
    })
```

### 本番に持っていくとき

- お手本の `XxxDatabase.Commit`（変更のリストを受け取る）は、本番では DB のトランザクション（`DbTransaction`、Dapper や SqlHydra など）に置き換える。アウトボックスと処理済みメッセージは、そのコンテキストの DB のテーブルにする。
- `OutboxRelay` は、本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形にしてよい。その場合も「アウトボックスに記録 → コミット後に送信」の形は変えない。
- 配信の失敗が続くメッセージは、デッドレターに移して調査する。

## ② プロセス層で1つのトランザクションにまとめる（例外）

同じ DB を使っていて、遅れている間の状態を業務として説明できない場合だけ使う。
ワークフローが「保存しない純粋な関数」なので、両方のワークフローを先に実行し、結果をまとめて保存できる。

```fsharp
// Processes/Checkout — 注文と在庫を同時に確定しなければならない場合だけ（理由をコメントに書く）
// 各コンテキストは、判断だけして「変更内容」を返す関数を Contracts に公開する
let checkout
    (ordering: OrderingDecisions)      // Ordering.Contracts の関数のレコード
    (inventory: InventoryDecisions)    // Inventory.Contracts の関数のレコード
    (saveAll: OrderChanges -> StockChanges -> Async<unit>)   // 両コンテキストが同じ DB を使っている前提
    (command: CheckoutCommand)
    =
    asyncResult {
        // 1. 両方のワークフローを実行する（どちらも純粋。まだ何も保存していない）
        let! order = ordering.DecidePlaceOrder command.Order |> AsyncResult.mapError OrderingRejected
        let! stock = inventory.DecideReservation order.Lines |> Result.mapError StockRejected   // 失敗しても何も保存していない

        // 2. 両方の変更を1つのトランザクションで保存する
        do! saveAll order.Changes stock.Changes |> Async.map Ok
        return CheckoutCompleted order.OrderId
    }
```

- 多用すると、2つのコンテキストが同じ DB とトランザクションに縛られ、境界が形だけになる。使う箇所は少なくし、理由をコメントに書く。
- プロセス層は各コンテキストの Contracts だけを参照する。Domain や Infrastructure を直接参照しない。

## ③ サガ（補償処理）

DB やサービスが分かれていて、1つのトランザクションにできない場合。①の流れに「失敗したら、前の手順を取り消す」イベントを足す。

```
注文を受け付ける → 決済を確保する → 在庫を引き当てる
                                       └ 失敗 → 決済を取り消す → 注文を取り消す
```

- 取り消しの各段階も、ドメインの状態（`PaymentReleasing` など）とイベントとして設計する。
- 取り消し（補償）も冪等にする。
- 手順が多い場合は、流れを管理するプロセスマネージャー（状態を持つワークフロー）を作る。

## 境界を見直すサイン

- 2つのコンテキストを、ほぼすべてのリクエストで同時に更新している
- 片方の不変条件を守るのに、もう片方の最新の状態がいつも必要
- イベントのやり取りが往復ばかりで、どちらかが相手の内部の判断を代わりにしている

こうしたときは、2つを1つのコンテキストにまとめる（または集約の切り方を変える）ことを検討する。

## テスト

- ワークフローは純粋なので、単体テストでは依存をラムダで渡すだけでよい（`StockReservationTests.fs`）。
- 流れ全体は、実際の組み立て（`compose`）を使い、アウトボックスの配信だけをテストから手で進めて確かめる（`CrossContextFlowTests.fs`）。
  - 引き当て待ち → 確定
  - 在庫不足 → 取り消し（在庫は減らない）
  - 同じイベントを2回配信しても、在庫は1回しか減らない
