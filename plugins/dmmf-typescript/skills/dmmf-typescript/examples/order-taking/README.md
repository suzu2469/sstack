# OrderTaking（TypeScript）— 『Domain Modeling Made Functional』の注文ワークフローのお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、本の流儀のまま TypeScript で書いたものです。
注文・カタログ・在庫の3つのコンテキストがあり、どれも同じ3層構成にしています。
カタログは「製品の登録（コマンドのワークフロー）」「見積もり（クエリのワークフロー）」「製品一覧（ポリシーを通す薄いクエリ）」の3種類を示しています（ルール11）。
注文を受け付けると在庫コンテキストが在庫を引き当て、その結果で注文が確定か取り消しに進みます。コンテキストをまたぐ更新は、アウトボックスとイベントで結果整合させています（ルール15）。
どのワークフローも「読み込み → 判断 → 保存」までを自分で行い、I/O は依存の関数を通します。infrastructure には、依存の関数の実装・変換・トランザクションなどの技術的な処理・組み立てだけを書いています（ルール7）。
コーディングエージェントには「新しいコードはこのリポジトリに倣って書くこと」と指示して使います。
読むときは、まずワークフローの文書と形式仕様（`docs/workflows/README.md` から辿る `.md` と `.qnt`）で流れ・イベントのつながり・守る性質を掴み、それからコードを読みます。

```sh
npm install
npm run check   # 型チェック → lint → 依存の向き → テスト
npm start       # http://localhost:3000
```

使っているもの: TypeScript 6.0（strict）、Hono（HTTP）、zod（DTO の形の確認だけ）、Vitest、fast-check、ESLint（typescript-eslint、eslint-plugin-functional）、dependency-cruiser。
Result は依存を増やさないよう `src/lib/result.ts` に自前で書いています。

## 構成（ルール14）

```
src/
  lib/                      純粋なライブラリ（Result、Brand、NonEmptyArray）。業務の概念は置かない。どの層から使ってもよい
  shared-kernel/            複数のコンテキストで意味が完全に同じ小さな型（ValidationError、ConstrainedType）
  messaging/                アウトボックスと配信の技術的な部品（業務の概念は置かない）
  ordering/
    contracts/              注文が外に公開する契約（イベントの DTO）
    domain/                 注文の型とワークフロー（アプリケーションの振る舞いはここだけ。I/O は依存の関数を通す）
      common/               複数のワークフローで使う型（制約付きの単純型、複合型、注文の状態）
      place-order/          注文を受け付ける。外には index.ts から公開するものだけを見せる
      apply-stock-reservation/ 在庫の引き当て結果を注文に反映する
      acknowledge-order/    確認メールを送る（OrderPlaced を受けて、コミットの後に動く）
    infrastructure/         依存の関数の実装（保存・外部サービス）、腐敗防止層、DTO の変換、イベントの受け取り、組み立て、エンドポイント
  catalog/
    contracts/              カタログが外に公開する契約（ProductSummary、CatalogQueries、ProductRegisteredDto）
    domain/                 カタログの型、権限・公開範囲のポリシー、製品の登録・見積もりのワークフロー、薄いクエリ
    infrastructure/         保存・読み込みの実装、DTO の変換、組み立て、エンドポイント
  inventory/
    contracts/              在庫が外に公開するイベント
    domain/                 在庫の型とワークフロー（在庫の引き当て）
    infrastructure/         保存・読み込みの実装、注文のイベントの受け取り（腐敗防止層）、組み立て
  host/                     各コンテキストを組み立ててエンドポイントを登録し、アウトボックスの配信を始めるだけ
tests/                      ワークフロー、プロパティベース、HTTP、コンテキストをまたぐ流れ、依存の向きのテスト
```

依存の向き（`.dependency-cruiser.cjs` で検査）:

| フォルダー | import してよいもの |
|---|---|
| `src/lib`、`src/shared-kernel` | `src/lib` だけ |
| `src/messaging` | `src/lib` と npm パッケージだけ |
| `<ctx>/domain` | 自分の domain と `src/lib`、`src/shared-kernel` だけ（npm パッケージや Node の組み込みモジュールも不可） |
| `<ctx>/contracts` | 自分の contracts と `src/lib` だけ |
| `<ctx>/infrastructure` | 自分の domain と contracts、他のコンテキストの contracts、`src/lib`、`src/shared-kernel`、`src/messaging`、npm パッケージ |
| `host` | 各コンテキストの infrastructure と `src/messaging` |

ワークフローの `internal-types.ts` と `implementation.ts` は、そのフォルダーの外から import できません（`index.ts` 経由にする）。

## 主なファイル

| パス | 内容 | ルール |
|---|---|---|
| `src/ordering/domain/common/simple-types.ts` | 制約付きの単純型（ブランド型 + create/value のコンパニオン） | 1, 2, 3 |
| `src/ordering/domain/common/compound-types.ts` | 複合型（`CustomerInfo`、`Address`） | 1, 10 |
| `src/ordering/domain/place-order/public-types.ts` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/ordering/domain/place-order/internal-types.ts` | 途中の状態（`ValidatedOrder`）と各ステップの関数の型 | 4, 5 |
| `src/ordering/domain/place-order/implementation.ts` | Validate → Price → CreateEvents → Save の実装（明細のない注文は検証エラー） | 3, 5, 6, 7 |
| `src/ordering/contracts/index.ts` | 他のコンテキストに公開するイベントの DTO | 8, 12 |
| `src/ordering/infrastructure/ordering-module.ts` | 注文コンテキストの入口（`compose`、`mapEndpoints`） | 7, 14 |
| `src/ordering/infrastructure/place-order/catalog-adapter.ts` | 腐敗防止層。カタログの `CatalogQueries` を注文の関数の型に変換 | 12 |
| `src/ordering/infrastructure/place-order/external-services.ts` | 外部サービスの仮実装（住所確認、メール送信） | 7 |
| `src/ordering/infrastructure/place-order/order-form-dto.ts`、`event-mapping.ts` | HTTP の入力 DTO（zod）と、ドメイン型 → 契約・応答 DTO の変換 | 8 |
| `src/shared-kernel/validation.ts` | `ValidationError` と、制約付きの型を作るヘルパー | 1, 13 |
| `src/ordering/domain/common/order-lifecycle.ts` | 注文の状態（引き当て待ち → 確定 / 取り消し）と価格計算済みの注文 | 4, 15 |
| `src/ordering/domain/apply-stock-reservation/` | 在庫の引き当て結果を注文に反映するワークフロー | 15 |
| `src/ordering/domain/acknowledge-order/` | 確認メールを送るワークフロー。注文の保存とは別のワークフローにし、OrderPlaced を受けて動く。送ったかどうかの記録で2回目を防ぐ | 7, 15 |
| `src/ordering/infrastructure/acknowledge-order/` | 自分の OrderPlaced の受け取り（外部への副作用を含むのでトランザクションで包まない）。送信サービスが受け付けなければ「あとで送り直す」（`RetryLater`）と答える | 7, 15 |
| `src/ordering/infrastructure/order-storage.ts` | ワークフローの保存・読み込みの依存の実装（注文の保存とイベントのアウトボックスへの記録を1つのトランザクションで） | 7, 15 |
| `src/ordering/infrastructure/apply-stock-reservation/` | 在庫のイベントの受け取り（変換・トランザクション・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/ordering/infrastructure/ordering-database.ts` | 注文の DB の代わり（`transaction` の中の書き込みを、すべて反映するか何も反映しないか） | 15 |
| `src/catalog/contracts/index.ts` | カタログの公開契約（`ProductSummary`、`CatalogQueries`、`ProductRegisteredDto`） | 12 |
| `src/catalog/domain/common/product-access-policy.ts` | 誰が何を見てよいか・してよいかのポリシー（純粋関数） | 11 |
| `src/catalog/domain/register-product/` | 製品の登録。権限の確認・重複の確認・イベントがあるのでワークフロー（コマンド）。保存は製品コードがまだ登録されていないときだけ追加し、登録済みの製品を上書きしない | 11 |
| `src/catalog/domain/quote-price/` | 見積もり。状態は変えないが、検証・見積もれる（公開中の）製品かの判定・割引（0.01 未満は切り捨て）のルールがあるのでワークフロー（クエリ）。誰が頼んでも同じなので、操作している人は受け取らない | 11 |
| `src/catalog/domain/product-queries.ts` | 製品一覧・詳細。見てよいものを絞り込むだけなので薄いクエリ（読み込みを受け取る小さな関数）。ポリシーは必ず通す | 11 |
| `src/catalog/infrastructure/product-storage.ts`、`product-store.ts` | ワークフローと薄いクエリの保存・読み込みの依存の実装（製品の追加は、確かめることと追加することを1回の操作で行う。本番では製品コードの一意制約） | 7 |
| `src/catalog/infrastructure/catalog-queries.ts` | 他のコンテキストに公開する問い合わせ（契約の形との変換だけ） | 12 |
| `src/catalog/infrastructure/catalog-module.ts` | カタログの入口（`compose`、`mapEndpoints`） | 7, 14 |
| `src/inventory/domain/reserve-stock/` | 在庫を引き当てるワークフロー（全部引き当てるか、まったく引き当てないか） | 15 |
| `src/inventory/infrastructure/stock-storage.ts` | 在庫の読み込み・保存の依存の実装 | 7 |
| `src/inventory/infrastructure/order-placed-handler.ts` | 注文の OrderPlaced の受け取り（変換・トランザクション・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/messaging/` | アウトボックス、配信（`dispatchAll`、`startOutboxRelay`）、ハンドラーとその答え（`Handled` / `RetryLater`）、重複の除外（`receiveOnce`）。「あとで送り直す」と答えられたメッセージは配信済みにせず次の回に届け直し、ほかのメッセージの配信は止めない | 15 |
| `src/host/app.ts`、`main.ts` | 各コンテキストを組み立ててエンドポイントを登録し、アウトボックスの配信を始めるだけ | 14, 15 |
| `tests/place-order.test.ts` | ワークフローのテスト（モックライブラリなし） | — |
| `tests/simple-types.property.test.ts` | 制約付きの型のプロパティベーステスト（fast-check） | 1 |
| `tests/catalog.test.ts` | カタログのワークフローとポリシーのテスト | 11 |
| `tests/stock-reservation.test.ts` | 在庫の引き当てと、その結果の反映のワークフローのテスト | 15 |
| `tests/cross-context-flow.test.ts` | 注文 → 在庫 → 注文の流れ（確定、取り消し、重複配信、配信失敗の再試行、確認メールの送り直し）のテスト | 15 |
| `tests/outbox-relay.test.ts` | アウトボックスの配信のテスト（「あとで送り直す」と答えられたメッセージの扱い） | 15 |
| `tests/acknowledge-order.test.ts` | 確認メールのワークフローのテスト（送る、すでに送ってあれば送らない、送れなかったら記録せず、送り直したら送る） | 7 |
| `tests/http.test.ts` | HTTP の入口から出口までのテスト（サーバーを起動せず `app.request` で呼ぶ） | 8 |
| `tests/architecture.test.ts` | 依存の向きの検査 | 7, 12, 14 |

## 書き方の約束

- 制約付きの型は `Brand<string, "OrderId">` のブランド型にし、同じ名前の定数に `create` と `value` を置く。`as` でキャストしてよいのは `simple-types.ts` の中だけ（lint で検査）。
- ユニオン型の `switch` には `default` を書かず、ケースを列挙する。ケースを追加したときに型チェックと lint が漏れを教えてくれるようにするため。
- Result は「失敗なら早期リターン」で合成する（`if (!x.ok) return x;`）。ドメインで例外を投げない。
- フィールドはすべて `readonly`、配列は `readonly T[]`。ドメインで `let`、ループ、配列の書き換え、クラスを使わない（lint で検査）。
- 型は `interface` ではなく `type` で書く。

## 注意

- TypeScript は 6.0 系にしています。typescript-eslint がまだ TypeScript 7 に対応していないためです（作成時点）。対応したら上げてください。
- 金額は本と同じ値を使うために `number` のままにしています。見積もりの金額（`Money`）は、計算だけを 0.01 単位の整数で行い、割引の切り捨てで誤差が出ないようにしています。本番では整数の最小単位（円、セント）で持つか、decimal のライブラリを使ってください。
- 作成時に `npm run check`（型チェック、lint、依存の向き、86件のテスト）と `npm start` が通ることを確認しています。パッケージのバージョンは作成時点のものです。
