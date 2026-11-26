# ドメインをまたぐ更新（ルール15）

1つのリクエストで、複数のコンテキストのデータを更新したくなったときの扱い方。
基本は「**1つのトランザクションで更新するのは1つのコンテキストだけ**。ほかのコンテキストへは**イベントで伝え、少し遅れて整合させる**（結果整合）」。
実物は `examples/order-taking/`（注文 → 在庫の引き当て → 注文の確定 or 取り消し）。
お手本の DB はメモリ上の仮実装（`ordering-database.ts`、`inventory-database.ts`）で、`commit` に変更のリストを渡すと、すべて反映するか何も反映しないかのどちらかになる。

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

1. **ワークフローは純粋なまま。** イベントを返すだけで、保存も送信もしない。保存とアウトボックスへの記録は infrastructure で行う（`place-order-service.ts`）。
2. **状態の保存とイベントの記録は、同じトランザクションで行う（アウトボックス）。** 「保存してから送信する」と、間でプロセスが落ちたときにイベントが失われる。「送信してから保存する」と、保存に失敗したのにイベントだけ届く。アウトボックス表に記録し、コミット後に別の処理（`src/messaging/outbox-relay.ts` の `startOutboxRelay`）が配信する。
3. **イベントは少なくとも1回届く。受け取る側は冪等にする。** 配信は失敗すると繰り返すので、同じイベントが2回届くことがある。処理済みのメッセージ ID を、自分の状態の更新と同じトランザクションで記録し、2回目は何もしない（`order-placed-handler.ts`、`stock-reservation-handlers.ts`）。
4. **待っている間の状態を、業務上の正式な状態として型で表す（ルール4）。** `{ kind: "PendingStock" }` → `{ kind: "Confirmed" }` / `{ kind: "Cancelled" }`（判別可能なユニオン）。「確定済みの注文に結果が届いた」もドメインのエラー（`OrderAlreadyResolved`）として表し、Infrastructure では処理済みにして何もしない。
5. **相手から届いた業務上の失敗は、エラーではなくイベントにする。** 「在庫が足りない」は在庫コンテキストにとって正常な結果なので、`StockReservationFailed` イベントとして返す。
6. **受け取ったイベントは、受け取る側の腐敗防止層で自分の言葉に変換する（ルール12）。** 在庫の `StockReservedDto` は、注文の言葉（`{ kind: "StockWasReserved" }`）に変換してからワークフローに渡す（`inventory-adapter.ts`）。
7. **公開するイベントは contracts に置く。** 受け取る側は送る側の contracts だけを参照する。

```ts
// src/ordering/infrastructure/place-order/place-order-service.ts — 保存とアウトボックスを1つのトランザクションで
const toChanges = (domainEvent: PlaceOrderEvent): readonly OrderingChange[] => [
  ...(domainEvent.kind === "OrderPlaced"
    ? [{ kind: "SaveOrder", order: { kind: "PendingStock", order: domainEvent.order } } as const]
    : []),
  { kind: "AddToOutbox", event: toContract(domainEvent) },
];

export const createPlaceOrderService =
  (placeOrder: PlaceOrderWorkflow, database: OrderingDatabase): PlaceOrderService =>
  async (order) => {
    const result = await placeOrder(order);
    if (result.ok) database.commit(result.value.flatMap(toChanges));
    return result;
  };
```

```ts
// src/inventory/infrastructure/order-placed-handler.ts — 冪等な受け取り
handlerFor<OrderingEventDto>()("OrderPlaced", (messageId, orderPlaced) => {
  if (database.isProcessed(messageId)) return Promise.resolve();   // 2回目は何もしない

  const result = reserveStock(toCommand(orderPlaced));   // 腐敗防止層で在庫の言葉に変換してから
  if (!result.ok) return Promise.reject(new Error(...));

  // 処理済みの記録も、在庫の減算・イベントの記録と同じトランザクションで
  database.commit([{ kind: "MarkProcessed", messageId }, ...toChanges(result.value)]);
  return Promise.resolve();
});
```

### 本番に持っていくとき

- お手本の `commit` は、本番では DB のトランザクション（Kysely の `db.transaction()`、Prisma の `$transaction` など）に置き換える。アウトボックスと処理済みメッセージは、そのコンテキストの DB のテーブルにし、状態の保存と同じトランザクションで書き込む。
- アウトボックスの配信処理は、メッセージブローカー（Azure Service Bus、RabbitMQ など）に送る形にしてよい。その場合も「アウトボックスに記録 → コミット後に送信」の形は変えない。
- 配信の失敗が続くメッセージは、デッドレターに移して調査する。

## ② プロセス層で1つのトランザクションにまとめる（例外）

同じ DB を使っていて、遅れている間の状態を業務として説明できない場合だけ使う。
ワークフローが「保存しない純粋な関数」なので、両方のワークフローを先に実行し、結果をまとめて保存できる。

```ts
// processes/checkout — 注文と在庫を同時に確定しなければならない場合だけ（理由をコメントに書く）
// 各コンテキストは、判断だけして「変更内容」を返す関数を contracts に公開する
export const checkout =
  (ordering: OrderingDecisions, inventory: InventoryDecisions, saveAll: SaveAll) =>
  async (command: CheckoutCommand): Promise<Result<CheckoutCompleted, CheckoutError>> => {
    // 1. 両方のワークフローを実行する（どちらも純粋。まだ何も保存していない）
    const order = await ordering.decidePlaceOrder(command.order);
    if (!order.ok) return err({ kind: "OrderingRejected", error: order.error });

    const stock = inventory.decideReservation(order.value.lines);
    if (!stock.ok) return err({ kind: "StockRejected", error: stock.error });   // 何も保存していない

    // 2. 両方の変更を1つのトランザクションで保存する（両コンテキストが同じ DB を使っている前提）
    await saveAll(order.value.changes, stock.value.changes);
    return ok({ kind: "CheckoutCompleted", orderId: order.value.orderId });
  };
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

- ワークフローは純粋なので、単体テストでは依存を関数で渡すだけでよい（`tests/stock-reservation.test.ts`）。
- 流れ全体は、実際の組み立て（`createSystem`）を使い、アウトボックスの配信（`dispatchAll`）だけをテストから手で進めて確かめる（`tests/cross-context-flow.test.ts`）。
  - 引き当て待ち → 確定
  - 在庫不足 → 取り消し（在庫は減らない）
  - 同じイベントを2回配信しても、在庫は1回しか減らない
  - ハンドラーが失敗したメッセージは配信済みにならず、次回もう一度配信される
