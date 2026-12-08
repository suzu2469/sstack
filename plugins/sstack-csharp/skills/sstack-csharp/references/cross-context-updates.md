# ドメインをまたぐ更新（ルール15）

1つのリクエストで、複数のコンテキストのデータを更新したくなったときの扱い方。
基本は「**1つのトランザクションで更新するのは1つのコンテキストだけ**。ほかのコンテキストへは**イベントで伝え、少し遅れて整合させる**（結果整合）」。
実物は `examples/order-taking/`（注文 → 在庫の引き当て → 注文の確定 or 取り消し）。
お手本の DB はメモリ上の仮実装で、`OrderingSession` / `InventorySession`（本番では Scoped の `DbContext`）が書き込みをため、`SaveChangesAsync` で1つのトランザクションとしてまとめて反映する。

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
POST /orders（リクエストのスコープ）
  PlaceOrder（ワークフロー）
    検証・価格計算
    savePlacedOrder ┌ SaveChanges（1つのトランザクション）┐
                    │ 注文を保存（PendingStockOrder）     │
                    │ OrderPlaced をアウトボックスへ       │
                    └─────────────────────────────┘
  ── OrderPlaced（自分のコンテキストにも届く）──▶ AcknowledgeOrder（ワークフロー。ReceiveOnceAsync で包まない）
                                                   注文を読む → 送ったか確かめる → 確認メールを送る →
                                                   saveAcknowledgment（送った記録・OrderAcknowledgmentSent を SaveChanges）
                                                   送信サービスが受け付けなければ何も保存せず「あとで送り直す」（RetryLater）と答える
                         ── OrderPlaced ──▶     OrderPlacedHandler（メッセージのスコープ）
                                                  処理済みなら何もしない（ReceiveOnceAsync）
                                                  ReserveStock（ワークフロー）
                                                    在庫を読む → 判断 →
                                                    saveStockReservation
                                                  ┌ SaveChanges（1つのトランザクション）┐
                                                  │ 引き当て後の在庫                    │
                                                  │ StockReserved / Failed を記録        │
                                                  │ 処理済みのメッセージ ID を記録       │
                                                  └─────────────────────────────┘
StockReserved/FailedHandler ◀── StockReserved / StockReservationFailed ──
  処理済みなら何もしない（ReceiveOnceAsync）
  ApplyStockReservation（ワークフロー）
    注文を読む → 判断 → saveResolvedOrder
  ┌ SaveChanges（1つのトランザクション）──────┐
  │ 注文を ConfirmedOrder / CancelledOrder に │
  │ OrderConfirmed / Cancelled を記録         │
  │ 処理済みのメッセージ ID を記録            │
  └──────────────────────────────────┘
```

### 決まりごと

1. **ワークフローが保存まで行う（ルール7）。** 読み込み・判断・保存の順番はワークフローが決め、I/O はすべて依存の delegate を通す。保存の依存は「状態と、他に知らせるイベントをまとめて保存する」delegate（`SavePlacedOrder`、`SaveResolvedOrder`、`SaveStockReservation`）にする。Infrastructure は「どう保存するか」（`DbContext` への追加、アウトボックスへの記録、契約の DTO への変換、`SaveChangesAsync`）だけを実装する（`OrderStore`、`StockStore`）。
2. **状態の保存とイベントの記録は、同じトランザクションで行う（アウトボックス）。** 「保存してから送信する」と、間でプロセスが落ちたときにイベントが失われる。「送信してから保存する」と、保存に失敗したのにイベントだけ届く。アウトボックス表に記録し、コミット後に別の処理（`OutboxRelay`）が配信する。トランザクションの後に行いたいこと（メール送信など）は、同じワークフローで続けて呼ばず、イベントで動く別のワークフローにする（下の「コミットの後に行いたいこと」）。
3. **イベントは少なくとも1回届く。受け取る側は冪等にする。** 配信は失敗すると繰り返すので、同じイベントが2回届くことがある。ハンドラーは `Inbox.ReceiveOnceAsync`（`Messaging/Inbox.cs`）で処理済みのメッセージ ID を確かめて記録し、その中でワークフローを呼ぶ。`OutboxRelay` は、受け取るハンドラーがすべて処理し終え、どれも「あとで送り直す」（`RetryLater`）と答えなかったメッセージだけを配信済みにする。ハンドラーの答えは例外ではなく値（`HandlingOutcome` = `Handled` または `RetryLater`）で返す。「あとで送り直す」メッセージは次の配信でもう一度届き、そのメッセージがあっても後ろのメッセージの配信は止めない。配信済みにした数にも数えないので、「なくなるまで繰り返す」配信がそのメッセージで回り続けることはない。
4. **処理済みの記録とワークフローの保存を、同じ `SaveChanges` に入れる。** `OutboxRelay` はメッセージごとに DI のスコープを作るので、ハンドラーとワークフローの依存は同じ Scoped の `DbContext`（お手本では `OrderingSession`）を使う。ハンドラーが記録した処理済みのメッセージ ID は、ワークフローの保存の `SaveChangesAsync` で一緒に反映される。ワークフローが保存しなかったとき（ドメインのエラー）は、`ReceiveOnceAsync` の最後に処理済みの記録だけを反映する。
5. **ハンドラーに業務の判断を書かない。** ハンドラーがするのは、腐敗防止層での変換・重複の除外・ワークフローの呼び出しだけ。ワークフローが返したドメインのエラー（`OrderAlreadyResolved` など）は、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。例外（インフラの障害）だけが何も反映されずに終わり、もう一度配信される。
6. **待っている間の状態を、業務上の正式な状態として型で表す（ルール4）。** `PendingStockOrder` → `ConfirmedOrder` / `CancelledOrder`。保存の依存が受け取れる状態も、この型で絞る（`SavePlacedOrder` は引き当て待ちの注文だけ）。
7. **相手から届いた業務上の失敗は、エラーではなくイベントにする。** 「在庫が足りない」は在庫コンテキストにとって正常な結果なので、`StockReservationFailed` イベントとして返す。
8. **受け取ったイベントは、受け取る側の腐敗防止層で自分の言葉に変換する（ルール12）。** 在庫の `StockReservedDto` は、注文の `StockWasReserved` に変換してからワークフローに渡す（`InventoryAdapter`）。
9. **公開するイベントは Contracts に置く。** 受け取る側は送る側の Contracts だけを参照する。

```csharp
// Ordering.Domain/PlaceOrder/Workflow.cs — ワークフローが保存まで行う
var events = CreateEvents(order);
await savePlacedOrder(new PendingStockOrder(order), events);
return events;   // 確認メールはここでは送らない

// Ordering.Infrastructure/OrderStore.cs — 「どう保存するか」だけを実装する（SavePlacedOrder に合うメソッド）
public Task SavePlacedAsync(PendingStockOrder order, IReadOnlyList<PlaceOrderEvent> events)
{
    session.SaveOrder(order);
    foreach (var placed in events)
        session.AddToOutbox(EventMapping.ToContract(placed).Data);   // 同じトランザクションでアウトボックスへ
    return session.SaveChangesAsync();
}
```

```csharp
// Inventory.Infrastructure/OrderPlacedHandler.cs — 変換・重複の除外・呼び出しだけ
protected override Task<HandlingOutcome> HandleAsync(Guid messageId, OrderPlacedDto orderPlaced) =>
    Inbox.ReceiveOnceAsync(session, messageId, async () =>
    {
        var result = await reserveStock(ToCommand(orderPlaced));   // 腐敗防止層で在庫の言葉に変換してから
        if (result is Err<ValidationError> err) logger.LogWarning(...);   // ドメインのエラーは処理済みにして記録だけ
    });
```

### コミットの後に行いたいこと（メール送信など）

保存の後に外の世界へ何かをしたい（確認メールを送る、外部サービスに通知する）ときは、同じワークフローの中で続けて呼ばず、ワークフローを分ける。

- 保存するワークフローは、状態と一緒にイベント（`OrderPlaced`）をアウトボックスに記録して終わる。
- コミットの後、`OutboxRelay` がそのイベントを別の小さなワークフロー（`AcknowledgeOrder`）に届ける。受け取る側は自分のコンテキストでもよい。
- 同じワークフローで保存の後に続けて呼ぶと、保存の依存の `SaveChanges` がまだ呼ばれていない構成ではコミットの前に実行されてしまう。コミット直後に落ちれば実行されず、失敗しても送り直されない。
- 外部への副作用を含むワークフローのハンドラーは `Inbox.ReceiveOnceAsync` で包まない（`OrderPlacedAcknowledgmentHandler`）。2回目の実行は、業務の記録（この注文に確認メールを送ったか）で防ぐ。送信と記録の間で落ちれば2回送られうるので、必要なら送信サービスの冪等キー（注文 ID など）を使う。
- 送信サービスが受け付けなかったとき（`AcknowledgmentNotSent`）は、ワークフローは何も保存せず、ハンドラーが「あとで送り直す」（`RetryLater`）と答える。`OutboxRelay` は OrderPlaced を配信済みにしないので、次の配信でもう一度届き、送り直す。同じ OrderPlaced は在庫のハンドラーにももう一度届くが、そちらは処理済みの記録で捨てる。本番では、送り直す回数の上限と間隔を決め、上限を超えたメッセージはデッドレターに移す。
- 本の「長く続くワークフローは、外の世界を待つところで分け、イベントでつなぐ」に当たる。本の PlaceOrder は確認メールの送信まで含むが、注文を保存しない例なので、この問題は扱っていない。

### 本番に持っていくとき

- お手本の `XxxSession` は、本番では Scoped の `DbContext` に置き換える。`SaveChangesAsync` の1回の呼び出しが1つのトランザクションになる。アウトボックスと処理済みメッセージは、そのコンテキストの DB のテーブル（`DbSet`）にする。
- 読んでから保存するまでの間に他の処理が同じ行を書き換えるおそれがあるなら、同時実行制御（行のバージョン列による楽観的同時実行制御など）を入れる。競合したら例外になり、メッセージはもう一度配信される。
- `OutboxRelay` は、本番ではメッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形にしてよい。その場合も「アウトボックスに記録 → コミット後に送信」の形は変えない。
- 配信の失敗が続くメッセージや、ドメインのエラーで処理できなかったメッセージは、デッドレターに移して調査する。

## ② プロセス層で1つのトランザクションにまとめる（例外）

同じ DB を使っていて、遅れている間の状態を業務として説明できない場合だけ使う。
プロセス層で1つのトランザクションを始め、その中で両方のコンテキストのワークフローを順に呼ぶ。どちらかがドメインのエラーを返したら、トランザクションを確定せずに終える（何も反映されない）。

```csharp
// Processes/Checkout — 注文と在庫を同時に確定しなければならない場合だけ（理由をコメントに書く）
// 両コンテキストが同じ DB（同じ接続）を使っている前提。各ワークフローの保存は、外側のトランザクションに参加する
public sealed class CheckoutProcess(
    PlaceOrderWorkflow placeOrder,       // 各コンテキストが Contracts で公開する入口
    ReserveStockWorkflow reserveStock,
    SharedDatabase database)
{
    public async Task<Result<CheckoutCompleted, CheckoutError>> ExecuteAsync(CheckoutCommand command)
    {
        await using var transaction = await database.BeginTransactionAsync();

        var order = await placeOrder(command.Order);
        if (order is Err<PlaceOrderError> orderError) return ...;   // Commit しないので、何も反映されない

        var stock = await reserveStock(ToReservation(order));
        if (stock is Err<ValidationError> stockError) return ...;   // 注文の保存も反映されない

        await transaction.CommitAsync();
        return ...;
    }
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

- ワークフローの依存は delegate なので、単体テストでは読み込みにメモリ上の値を返し、保存の依存は渡された内容をリストに記録して確かめる（`StockReservationTests.cs`、`PlaceOrderTests.cs`）。「エラーなら何も保存しない」「すでに送ってあれば送らない」も確かめる（`AcknowledgeOrderTests.cs`）。
- 流れ全体は、実際の DI の登録を使い、アウトボックスの配信だけをテストから手で進めて確かめる（`CrossContextFlowTests.cs`）。
  - 引き当て待ち → 確定
  - 在庫不足 → 取り消し（在庫は減らない）
  - 同じイベントを2回配信しても、在庫は1回しか減らない
  - 配信済みにする前に落ちてもう一度配信されても、在庫は1回しか減らない
  - 確認メールはコミットの後に1回だけ送られ、OrderPlaced がもう一度届いても2回目は送られない
  - 送信サービスが受け付けなければ何も記録せず、OrderPlaced は配信済みにならない。後ろのメッセージは同じ回に配信され、次の配信で送り直して1回だけ記録する（在庫は1回しか減らない）
- 配信の決まり（「あとで送り直す」メッセージは配信済みにしない、後ろのメッセージは止めない、なくなるまで繰り返す配信が止まる）は、テスト用の小さなアウトボックスとハンドラーで確かめる（`OutboxRelayTests.cs`）。
