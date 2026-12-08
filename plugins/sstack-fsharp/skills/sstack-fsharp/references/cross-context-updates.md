# ドメインをまたぐ更新（ルール15）

1つのリクエストで、複数のコンテキストのデータを更新したくなったときの扱い方。
基本は「**1つのトランザクションで更新するのは1つのコンテキストだけ**。ほかのコンテキストへは**イベントで伝え、少し遅れて整合させる**（結果整合）」。
実物は `examples/order-taking/`（注文 → 在庫の引き当て → 注文の確定 or 取り消し）。
お手本の DB はメモリ上の仮実装（`OrderingDatabase`、`InventoryDatabase`）で、`Transaction` に渡した処理の中の書き込みは、処理が成功すればすべて反映され、例外で終われば何も反映されない。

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
  PlaceOrder（ワークフロー）
    検証・価格計算
    savePlacedOrder ┌ 1つのトランザクション ─────┐
                    │ 注文を保存（PendingStock） │
                    │ OrderPlaced をアウトボックスへ│
                    └────────────────────────┘
  ── OrderPlaced（自分のコンテキストにも届く）──▶ AcknowledgeOrder（ワークフロー。トランザクションで包まない）
                                                   注文を読む → 送ったか確かめる → 確認メールを送る →
                                                   saveAcknowledgment（送った記録・OrderAcknowledgmentSent）
                                                   送信サービスが受け付けなければ、何も保存せず「あとで送り直す」
                         ── OrderPlaced ──▶     OrderPlacedHandler
                                                ┌ 1つのトランザクション ─────────────┐
                                                │ 処理済みなら何もしない（receiveOnce）│
                                                │ ReserveStock（ワークフロー）        │
                                                │   在庫を読む → 判断 →              │
                                                │   saveStockReservation             │
                                                │   （引き当て後の在庫・イベント）    │
                                                │ 処理済みのメッセージ ID を記録      │
                                                └──────────────────────────────┘
StockReserved/FailedHandler ◀── StockReserved / StockReservationFailed ──
┌ 1つのトランザクション ─────────────────┐
│ 処理済みなら何もしない（receiveOnce）  │
│ ApplyStockReservation（ワークフロー）  │
│   注文を読む → 判断 → saveResolvedOrder│
│   （Confirmed / Cancelled・イベント）  │
│ 処理済みのメッセージ ID を記録         │
└───────────────────────────────┘
```

### 決まりごと

1. **ワークフローが保存まで行う（ルール7）。** 読み込み・判断・保存の順番はワークフローが決め、I/O はすべて依存の関数を通す。保存の依存は「状態と、他に知らせるイベントをまとめて保存する」関数の型（`SavePlacedOrder`、`SaveResolvedOrder`、`SaveStockReservation`）にする。Infrastructure は「どう保存するか」（トランザクション、アウトボックスへの記録、契約の DTO への変換）だけを実装する（`OrderStorage`、`StockStorage`）。
2. **状態の保存とイベントの記録は、同じトランザクションで行う（アウトボックス）。** 「保存してから送信する」と、間でプロセスが落ちたときにイベントが失われる。「送信してから保存する」と、保存に失敗したのにイベントだけ届く。アウトボックス表に記録し、コミット後に別の処理（`OutboxRelay`）が配信する。トランザクションの後に行いたいこと（メール送信など）は、同じワークフローで続けて呼ばず、イベントで動く別のワークフローにする（下の「コミットの後に行いたいこと」）。
3. **イベントは少なくとも1回届く。受け取る側は冪等にする。** 配信は失敗すると繰り返すので、同じイベントが2回届くことがある。ハンドラーはトランザクションを始め、`Inbox.receiveOnce`（`Messaging/Outbox.fs`）で処理済みのメッセージ ID を確かめて記録し、その中でワークフローを呼ぶ。処理済みの記録はワークフローの保存と同じトランザクションに入る。
4. **読み込みから保存までを1つのトランザクションにする。** ハンドラーでは、そのトランザクションを使う依存の実装を部分適用して、トランザクションごとにワークフローを組み立てる（`applyStockReservationIn`、`reserveStockIn`）。読んでから保存するまでの間に、他の処理が同じ注文や在庫を書き換えることを防ぐ。
5. **ハンドラーに業務の判断を書かない。** ハンドラーがするのは、腐敗防止層での変換・トランザクションの開始・重複の除外・ワークフローの呼び出しだけ。ワークフローが返したドメインのエラー（`OrderAlreadyResolved` など）は、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。例外（インフラの障害）だけがトランザクションごと取り消され、もう一度配信される。
6. **待っている間の状態を、業務上の正式な状態として型で表す（ルール4）。** `PendingStock` → `Confirmed` / `Cancelled`（`OrderState` の判別共用体）。
7. **相手から届いた業務上の失敗は、エラーではなくイベントにする。** 「在庫が足りない」は在庫コンテキストにとって正常な結果なので、`StockReservationFailed` イベントとして返す。
8. **受け取ったイベントは、受け取る側の腐敗防止層で自分の言葉に変換する（ルール12）。** 在庫の `StockReservedDto` は、注文の `StockWasReserved` に変換してからワークフローに渡す（`InventoryAdapter`）。
9. **公開するイベントは Contracts に置く。** 受け取る側は送る側の Contracts だけを参照する。

```fsharp
// Ordering.Domain/PlaceOrder/Implementation.fs — ワークフローが保存まで行う
let events = createEvents pricedOrder
do! savePlacedOrder (PendingStock pricedOrder) events |> Async.map Ok
return events   // 確認メールはここでは送らない

// Ordering.Infrastructure/OrderStorage.fs — 「どう保存するか」だけを実装する
let savePlacedOrder (database: OrderingDatabase) : SavePlacedOrder =
    fun order events ->
        database.Transaction(fun tx ->
            async {
                tx.SaveOrder order

                for placed in events do
                    tx.AddToOutbox((EventMapping.toContract placed).Data)   // 同じトランザクションでアウトボックスへ
            })
```

```fsharp
// Inventory.Infrastructure/OrderPlacedHandler.fs — 変換・トランザクション・重複の除外・呼び出しだけ
MessageHandler.forEvent<OrderPlacedDto> (fun messageId orderPlaced ->
    async {
        do!
            database.Transaction(fun tx ->
                Inbox.receiveOnce tx.Inbox messageId (fun () ->
                    async {
                        match! reserveStockIn tx (toCommand orderPlaced) with   // 腐敗防止層で在庫の言葉に変換してから
                        | Ok _ -> ()
                        | Error error -> log $"..."   // ドメインのエラーは処理済みにして記録だけ。例外なら全部取り消されて再配信
                    }))

        return HandlerOutcome.Handled   // 処理済みの記録があるので、もう一度届いても捨てる。送り直しは頼まない
    })

// Inventory.Infrastructure/InventoryModule.fs — トランザクションごとに依存を部分適用してワークフローを組み立てる
let reserveStockIn: OrderPlacedHandler.ReserveStockIn =
    fun tx -> Implementation.reserveStock (StockStorage.getAvailableStock tx) (StockStorage.saveStockReservation tx)
```

### コミットの後に行いたいこと（メール送信など）

保存の後に外の世界へ何かをしたい（確認メールを送る、外部サービスに通知する）ときは、同じワークフローの中で続けて呼ばず、ワークフローを分ける。

- 保存するワークフローは、状態と一緒にイベント（`OrderPlaced`）をアウトボックスに記録して終わる。
- コミットの後、アウトボックスの配信がそのイベントを別の小さなワークフロー（`AcknowledgeOrder`）に届ける。受け取る側は自分のコンテキストでもよい。
- 同じワークフローで保存の後に続けて呼ぶと、ハンドラーがワークフロー全体をトランザクションで包む場合はコミットの前に実行されてしまう。コミット直後に落ちれば実行されず、失敗しても送り直されない。
- 外部への副作用を含むワークフローはトランザクションで包まない（`AcknowledgmentHandler.fs`）。2回目の実行は `Inbox.receiveOnce` ではなく、業務の記録（この注文に確認メールを送ったか）で防ぐ。送信と記録の間で落ちれば2回送られうるので、必要なら送信サービスの冪等キー（注文 ID など）を使う。
- 送信サービスが受け付けなかったとき（`NotSent`）は、ワークフローは何も保存せずに終わり、ハンドラーが「あとで送り直す」（`HandlerOutcome.RetryLater`）と答える。例外にはしない。`OutboxRelay` は、受け取るハンドラーがすべて処理し終え、どれも送り直しを頼まなかったメッセージだけを配信済みにするので、`OrderPlaced` は配信済みにならず、次の配信でもう一度届く。送り直しを待つメッセージがあっても、その後ろのメッセージの配信は止めない。送り直しを待つメッセージは配信済みの数に入れないので、「新しいイベントがなくなるまで繰り返す」配信（`dispatchAll`）も止まる。
- もう一度届いた `OrderPlaced` は在庫の引き当てにも届くが、そちらは処理済みのメッセージの記録で捨てる（在庫は1回しか減らない）。
- 本の「長く続くワークフローは、外の世界を待つところで分け、イベントでつなぐ」に当たる。本の PlaceOrder は確認メールの送信まで含むが、注文を保存しない例なので、この問題は扱っていない。

### 本番に持っていくとき

- お手本の `Transaction` は、本番では DB のトランザクション（`DbTransaction`、Dapper や SqlHydra など）に置き換える。トランザクション（接続とトランザクションのオブジェクト）を依存の実装に渡す形は同じ。アウトボックスと処理済みメッセージは、そのコンテキストの DB のテーブルにし、状態の保存と同じトランザクションで書き込む。
- `OutboxRelay` は、本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形にしてよい。その場合も「アウトボックスに記録 → コミット後に送信」の形は変えない。
- 配信の失敗が続くメッセージ、送り直しを頼まれ続けるメッセージ、ドメインのエラーで処理できなかったメッセージは、デッドレターに移して調査する。送り直す回数の上限と間隔は、本番で決める（お手本では決めていない）。

## ② プロセス層で1つのトランザクションにまとめる（例外）

同じ DB を使っていて、遅れている間の状態を業務として説明できない場合だけ使う。
プロセス層で1つのトランザクションを始め、そのトランザクションを使う依存を部分適用して、両方のコンテキストのワークフローを順に呼ぶ。どちらかがドメインのエラーを返したら、例外でトランザクションごと取り消す。

```fsharp
// Processes/Checkout — 注文と在庫を同時に確定しなければならない場合だけ（理由をコメントに書く）
// 各コンテキストは「トランザクションを受け取ってワークフローを返す関数」を Contracts の形で公開する
exception CheckoutRejected of CheckoutError

let checkout (database: SharedDatabase) (placeOrderIn: PlaceOrderIn) (reserveStockIn: ReserveStockIn) (command: CheckoutCommand) =
    async {
        try
            return!
                database.Transaction(fun tx ->
                    async {
                        match! placeOrderIn tx command.Order with
                        | Error e -> return raise (CheckoutRejected(OrderingRejected e))
                        | Ok order ->
                            match! reserveStockIn tx (toReservation order) with
                            | Error e -> return raise (CheckoutRejected(StockRejected e)) // 注文の保存も取り消される
                            | Ok _ -> return Ok(CheckoutCompleted(orderIdOf order))
                    })
        with CheckoutRejected error ->
            return Error error   // 取り消しの例外を Result に戻す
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

- ワークフローの依存は関数なので、単体テストでは読み込みにメモリ上の値を返し、保存の依存は渡された内容を記録して確かめる（`StockReservationTests.fs`、`PlaceOrderTests.fs`）。「エラーなら何も保存しない」「すでに送ってあれば送らない」も確かめる（`AcknowledgeOrderTests.fs`）。
- 流れ全体は、実際の組み立て（`compose`）を使い、アウトボックスの配信だけをテストから手で進めて確かめる（`CrossContextFlowTests.fs`）。
  - 引き当て待ち → 確定
  - 在庫不足 → 取り消し（在庫は減らない）
  - 同じイベントを2回配信しても、在庫は1回しか減らない
  - ワークフローの保存で障害が起きたら、処理済みの記録も取り消され、もう一度配信される
  - 確認メールはコミットの後に1回だけ送られ、OrderPlaced がもう一度届いても2回目は送られない
  - 送信サービスが確認メールを受け付けなければ、OrderPlaced は配信済みにならず、次の配信で送り直す（在庫は1回しか減らず、後ろのメッセージは同じ回に配信される）
