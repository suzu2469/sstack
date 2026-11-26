# OrderTaking（TypeScript）— 『Domain Modeling Made Functional』の注文ワークフローのお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、本の流儀のまま TypeScript で書いたものです。
注文（ワークフローで作るコアドメイン）とカタログ（読み取りと単純な CRUD だけの補助的な領域）の2つのコンテキストがあり、どちらも同じ3層構成にしています。
コーディングエージェントには「新しいコードはこのリポジトリに倣って書くこと」と指示して使います。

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
  lib/                      純粋なライブラリ（Result、Brand）。業務の概念は置かない。どの層から使ってもよい
  ordering/
    contracts/              注文が外に公開する契約（イベントの DTO）
    domain/                 注文の純粋な型とワークフロー（業務ルールはここだけ）
      common/               複数のワークフローで使う型（制約付きの単純型、複合型）
      place-order/          ワークフロー。外には index.ts から公開するものだけを見せる
    infrastructure/         外部サービス、カタログへの腐敗防止層、DTO の変換、組み立て、エンドポイント
  catalog/
    contracts/              カタログが外に公開する契約（ProductSummary、CatalogQueries）
    domain/                 カタログの業務ルールはまだないので空（ワークフローに格上げするときに使う）
    infrastructure/         保存、読み取り、単純な CRUD、組み立て、エンドポイント
  host/                     各コンテキストを組み立ててエンドポイントを登録するだけ
tests/                      ワークフロー、プロパティベース、HTTP、依存の向きのテスト
```

依存の向き（`.dependency-cruiser.cjs` で検査）:

| フォルダー | import してよいもの |
|---|---|
| `<ctx>/domain` | 自分の domain と `src/lib` だけ（npm パッケージや Node の組み込みモジュールも不可） |
| `<ctx>/contracts` | 自分の contracts と `src/lib` だけ |
| `<ctx>/infrastructure` | 自分の domain と contracts、他のコンテキストの contracts、npm パッケージ |
| `host` | 各コンテキストの infrastructure |

ワークフローの `internal-types.ts` と `implementation.ts` は、そのフォルダーの外から import できません（`index.ts` 経由にする）。

## 主なファイル

| パス | 内容 | ルール |
|---|---|---|
| `src/ordering/domain/common/simple-types.ts` | 制約付きの単純型（ブランド型 + create/value のコンパニオン） | 1, 2, 3 |
| `src/ordering/domain/common/compound-types.ts` | 複合型（`CustomerInfo`、`Address`） | 1, 10 |
| `src/ordering/domain/place-order/public-types.ts` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/ordering/domain/place-order/internal-types.ts` | 途中の状態（`ValidatedOrder`）と各ステップの関数の型 | 4, 5 |
| `src/ordering/domain/place-order/implementation.ts` | Validate → Price → Acknowledge → CreateEvents の実装 | 5, 6, 7 |
| `src/ordering/contracts/index.ts` | 他のコンテキストに公開するイベントの DTO | 8, 12 |
| `src/ordering/infrastructure/ordering-module.ts` | 注文コンテキストの入口（`compose`、`mapEndpoints`） | 7, 14 |
| `src/ordering/infrastructure/place-order/catalog-adapter.ts` | 腐敗防止層。カタログの `CatalogQueries` を注文の関数の型に変換 | 12 |
| `src/ordering/infrastructure/place-order/external-services.ts` | 外部サービスの仮実装（住所確認、メール送信） | 7 |
| `src/ordering/infrastructure/place-order/order-form-dto.ts`、`event-mapping.ts` | HTTP の入力 DTO（zod）と、ドメイン型 → 契約・応答 DTO の変換 | 8 |
| `src/catalog/contracts/index.ts` | カタログの公開契約（`ProductSummary`、`CatalogQueries`） | 12 |
| `src/catalog/infrastructure/` | 読み取り（`product-queries.ts`）と単純な CRUD（`product-commands.ts`）、`catalog-module.ts` | 11 |
| `src/host/app.ts` | 各コンテキストを組み立ててエンドポイントを登録するだけ | 14 |
| `tests/place-order.test.ts` | ワークフローのテスト（モックライブラリなし） | — |
| `tests/simple-types.property.test.ts` | 制約付きの型のプロパティベーステスト（fast-check） | 1 |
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
- 金額は本と同じ値を使うために `number` のままにしています。本番では整数の最小単位（円、セント）で持つか、decimal のライブラリを使ってください。
- 作成時に `npm run check` と `npm start` が通ることを確認しています。パッケージのバージョンは作成時点のものです。
