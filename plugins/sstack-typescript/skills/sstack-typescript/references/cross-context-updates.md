# ドメインをまたぐ更新（ルール15）

1つのリクエストで、複数のコンテキストのデータを更新したくなったときの扱い方。
基本は「**1つのトランザクションで更新するのは1つのコンテキストだけ**。ほかのコンテキストへは**イベントで伝え、少し遅れて整合させる**（結果整合）」。
実物は `examples/order-taking/`（注文 → 在庫の引き当て → 注文の確定 or 取り消し）。
お手本の DB はメモリ上の仮実装（`ordering-database.ts`、`inventory-database.ts`）で、`transaction` に渡した処理の中の書き込みは、処理が成功すればすべて反映され、失敗（reject）すれば何も反映されない。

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
                    │ 注文を保存（PendingStock）│
                    │ OrderPlaced をアウトボックスへ│
                    └────────────────────────┘
  ── OrderPlaced（自分のコンテキストにも届く）──▶ AcknowledgeOrder（ワークフロー。トランザクションで包まない）
                                                   注文を読む → 送ったか確かめる → 確認メールを送る →
                                                   saveAcknowledgment（送った記録・OrderAcknowledgmentSent）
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

1. **ワークフローが保存まで行う（ルール7）。** 読み込み・判断・保存の順番はワークフローが決め、I/O はすべて依存の関数を通す。保存の依存は「状態と、他に知らせるイベントをまとめて保存する」関数の型（`SavePlacedOrder`、`SaveResolvedOrder`、`SaveStockReservation`）にする。infrastructure は「どう保存するか」（トランザクション、アウトボックスへの記録、契約の DTO への変換）だけを実装する（`order-storage.ts`、`stock-storage.ts`）。
2. **状態の保存とイベントの記録は、同じトランザクションで行う（アウトボックス）。** 「保存してから送信する」と、間でプロセスが落ちたときにイベントが失われる。「送信してから保存する」と、保存に失敗したのにイベントだけ届く。アウトボックス表に記録し、コミット後に別の処理（`src/messaging/outbox-relay.ts` の `startOutboxRelay`）が配信する。トランザクションの後に行いたいこと（メール送信など）は、同じワークフローで続けて呼ばず、イベントで動く別のワークフローにする（下の「コミットの後に行いたいこと」）。
3. **イベントは少なくとも1回届く。受け取る側は冪等にする。** 配信は失敗すると繰り返すので、同じイベントが2回届くことがある。ハンドラーはトランザクションを始め、`receiveOnce`（`src/messaging/outbox.ts`）で処理済みのメッセージ ID を確かめて記録し、その中でワークフローを呼ぶ。処理済みの記録はワークフローの保存と同じトランザクションに入る。
4. **読み込みから保存までを1つのトランザクションにする。** ハンドラーでは、そのトランザクションを使う依存の実装を渡して、トランザクションごとにワークフローを組み立てる（`applyStockReservationIn`、`reserveStockIn`）。読んでから保存するまでの間に、他の処理が同じ注文や在庫を書き換えることを防ぐ。
5. **ハンドラーに業務の判断を書かない。** ハンドラーがするのは、腐敗防止層での変換・トランザクションの開始・重複の除外・ワークフローの呼び出しと、その結果を配信への答え（`HandlerOutcome` = `Handled` / `RetryLater`。`src/messaging/outbox.ts`）に読み替えることだけ。ワークフローが返したドメインのエラー（`OrderAlreadyResolved` など）は、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す（`Handled`）。例外（インフラの障害）だけがトランザクションごと取り消され、もう一度配信される。
6. **配信済みにするのは、受け取るハンドラーがすべて処理し終えたメッセージだけ。** どれかのハンドラーが「あとで送り直す」（`RetryLater`）と答えたら、配信（`dispatchPending`）はそのメッセージを配信済みにせず、次の回の配信でもう一度届ける。ほかのハンドラーにはそのまま渡し、後ろのメッセージの配信も止めない。同じ回の中では届け直さないので、「新しく配信済みにしたものがなくなるまで繰り返す」`dispatchAll` は、送り直しを待つメッセージがあっても終わる。もう一度届いたメッセージは、処理済みの記録を持つハンドラーが2回目を捨てる。
7. **待っている間の状態を、業務上の正式な状態として型で表す（ルール4）。** `PendingStockOrder` → `ConfirmedOrder` / `CancelledOrder`。保存の依存が受け取れる状態も、この型で絞る（`SavePlacedOrder` は引き当て待ちの注文だけ）。
8. **相手から届いた業務上の失敗は、エラーではなくイベントにする。** 「在庫が足りない」は在庫コンテキストにとって正常な結果なので、`StockReservationFailed` イベントとして返す。
9. **受け取ったイベントは、受け取る側の腐敗防止層で自分の言葉に変換する（ルール12）。** 在庫の `StockReservedDto` は、注文の言葉（`{ kind: "StockWasReserved" }`）に変換してからワークフローに渡す（`inventory-adapter.ts`）。
10. **公開するイベントは contracts に置く。** 受け取る側は送る側の contracts だけを参照する。

```ts
// src/ordering/domain/place-order/implementation.ts — ワークフローが保存まで行う（確認メールはここでは送らない）
const events = createEvents(pricedOrder.value);
await deps.savePlacedOrder({ kind: "PendingStock", order: pricedOrder.value }, events);
return ok(events);

// src/ordering/infrastructure/order-storage.ts — 「どう保存するか」だけを実装する
export const savePlacedOrder =
  (database: OrderingDatabase): SavePlacedOrder =>
  (order, events) =>
    database.transaction((tx) => {
      tx.saveOrder(order);
      events.forEach((placed) => tx.addToOutbox(toContract(placed)));   // 同じトランザクションでアウトボックスへ
      return Promise.resolve();
    });
```

```ts
// src/inventory/infrastructure/order-placed-handler.ts — 変換・トランザクション・重複の除外・呼び出しだけ
handlerFor<OrderingEventDto>()("OrderPlaced", async (messageId, orderPlaced) => {
  await database.transaction((tx) =>
    receiveOnce(tx, messageId, async () => {
      const result = await reserveStockIn(tx)(toCommand(orderPlaced));   // 腐敗防止層で在庫の言葉に変換してから
      if (!result.ok) log(...);   // ドメインのエラーは処理済みにして記録だけ。例外なら全部取り消されて再配信
    }),
  );
  return "Handled";   // 配信への答え。処理済みのメッセージがもう一度届いたときも Handled
});

// src/inventory/infrastructure/inventory-module.ts — トランザクションごとに依存を渡してワークフローを組み立てる
const reserveStockIn: ReserveStockIn = (tx) =>
  reserveStock({ getAvailableStock: getAvailableStock(tx), saveStockReservation: saveStockReservation(tx) });
```

### コミットの後に行いたいこと（メール送信など）

保存の後に外の世界へ何かをしたい（確認メールを送る、外部サービスに通知する）ときは、同じワークフローの中で続けて呼ばず、ワークフローを分ける。

- 保存するワークフローは、状態と一緒にイベント（`OrderPlaced`）をアウトボックスに記録して終わる。
- コミットの後、アウトボックスの配信がそのイベントを別の小さなワークフロー（`acknowledge-order`）に届ける。受け取る側は自分のコンテキストでもよい。
- 同じワークフローで保存の後に続けて呼ぶと、ハンドラーがワークフロー全体をトランザクションで包む場合はコミットの前に実行されてしまう。コミット直後に落ちれば実行されず、失敗しても送り直されない。
- 外部への副作用を含むワークフローはトランザクションで包まない（`acknowledge-order/order-placed-handler.ts`）。2回目の実行は `receiveOnce` ではなく、業務の記録（この注文に確認メールを送ったか）で防ぐ。送信と記録の間で落ちれば2回送られうるので、必要なら送信サービスの冪等キー（注文 ID など）を使う。
- 外の世界がまだ受け付けない（送信サービスが受け付けなかった `NotSent` など）ときは、ワークフローは何も保存せずに終わり、ハンドラーが「あとで送り直す」（`RetryLater`）と答える。メッセージは配信済みにならず、次の回の配信でもう一度届く。同じメッセージを受け取るほかのハンドラー（在庫の引き当て）は、処理済みの記録で2回目を捨てる。
- 本の「長く続くワークフローは、外の世界を待つところで分け、イベントでつなぐ」に当たる。本の PlaceOrder は確認メールの送信まで含むが、注文を保存しない例なので、この問題は扱っていない。

### 本番に持っていくとき

- お手本の `transaction` は、本番では DB のトランザクション（Kysely の `db.transaction().execute()`、Prisma の `$transaction` など）に置き換える。トランザクションのオブジェクト（Kysely の `trx` など）を依存の実装に渡す形は同じ。アウトボックスと処理済みメッセージは、そのコンテキストの DB のテーブルにし、状態の保存と同じトランザクションで書き込む。
- アウトボックスの配信処理は、メッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形にしてよい。その場合も「アウトボックスに記録 → コミット後に送信」の形は変えない。
- 配信の失敗が続くメッセージや、ドメインのエラーで処理できなかったメッセージは、デッドレターに移して調査する。「あとで送り直す」と答えられ続けるメッセージも、送り直す回数の上限と間隔を決め、上限を超えたらデッドレターに移す（お手本では上限を決めていない）。

## ② プロセス層で1つのトランザクションにまとめる（例外）

同じ DB を使っていて、遅れている間の状態を業務として説明できない場合だけ使う。
プロセス層で1つのトランザクションを始め、そのトランザクションを使う依存を渡して、両方のコンテキストのワークフローを順に呼ぶ。どちらかがドメインのエラーを返したら、例外でトランザクションごと取り消す。

```ts
// processes/checkout — 注文と在庫を同時に確定しなければならない場合だけ（理由をコメントに書く）
// 各コンテキストは「トランザクションを受け取ってワークフローを返す関数」を contracts の形で公開する
export const checkout =
  (database: SharedDatabase, ordering: PlaceOrderIn, inventory: ReserveStockIn) =>
  (command: CheckoutCommand): Promise<Result<CheckoutCompleted, CheckoutError>> =>
    database
      .transaction(async (tx) => {
        const order = await ordering(tx)(command.order);
        if (!order.ok) throw new CheckoutRejected({ kind: "OrderingRejected", error: order.error });

        const stock = await inventory(tx)(toReservation(order.value));
        if (!stock.ok) throw new CheckoutRejected({ kind: "StockRejected", error: stock.error }); // 注文の保存も取り消される

        return ok({ kind: "CheckoutCompleted", orderId: order.value.orderId });
      })
      .catch(fromCheckoutRejected);   // 取り消しの例外を Result に戻す
```

- 多用すると、2つのコンテキストが同じ DB とトランザクションに縛られ、境界が形だけになる。使う箇所は少なくし、理由をコメントに書く。
- プロセス層は各コンテキストの contracts だけを参照する。Domain や Infrastructure を直接参照しない。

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

- ワークフローの依存は関数なので、単体テストでは読み込みにメモリ上の値を返し、保存の依存は渡された内容を配列に記録して確かめる（`tests/stock-reservation.test.ts`、`tests/place-order.test.ts`）。「エラーなら何も保存しない」「すでに送ってあれば送らない」も確かめる（`tests/acknowledge-order.test.ts`）。
- 流れ全体は、実際の組み立て（`createSystem`）を使い、アウトボックスの配信（`dispatchAll`）だけをテストから手で進めて確かめる（`tests/cross-context-flow.test.ts`）。
  - 引き当て待ち → 確定
  - 在庫不足 → 取り消し（在庫は減らない）
  - 同じイベントを2回配信しても、在庫は1回しか減らない
  - ワークフローの保存で障害が起きたら、処理済みの記録も取り消され、もう一度配信される
  - 確認メールはコミットの後に1回だけ送られ、OrderPlaced がもう一度届いても2回目は送られない
  - ハンドラーが失敗したメッセージは配信済みにならず、次回もう一度配信される
  - 送信サービスが受け付けなかった確認メールは、OrderPlaced を配信済みにせずに次の回の配信で送り直し、1回だけ記録する。その間も、ほかのメッセージは配信する
- 配信そのものの決まり（「あとで送り直す」と答えられたメッセージの扱い）は、メモリ上のアウトボックスとハンドラーで確かめる（`tests/outbox-relay.test.ts`）。
