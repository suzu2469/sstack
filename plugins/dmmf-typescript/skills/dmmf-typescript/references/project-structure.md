# フォルダー構成と依存の向き（ルール14）

境界づけられたコンテキストごとに、同じ3層のフォルダーを作る。
ワークフローを使うコンテキストも使わないコンテキストも層の役割は同じで、違いは domain 層の厚さ（ワークフローやポリシーの量）だけにする。
実物は `examples/order-taking/`。

## 構成

```
src/
  lib/                        純粋なライブラリ（Result、Brand）。業務の概念は置かない
  shared-kernel/              複数のコンテキストで意味が完全に同じ小さな型（ValidationError、ConstrainedType）
  messaging/                  アウトボックスと配信の技術的な部品（業務の概念は置かない。ルール15）
  ordering/
    contracts/                注文が外に公開する契約（イベントの DTO など）
    domain/
      common/                 複数のワークフローで使う型（simple-types.ts、compound-types.ts、order-lifecycle.ts）
      place-order/            ワークフロー（public-types.ts、internal-types.ts、implementation.ts、index.ts）
      apply-stock-reservation/ 在庫の引き当て結果を注文に反映するワークフロー
    infrastructure/           注文の I/O、薄いクエリ、腐敗防止層、DTO の変換、イベントの受け取り、組み立て、エンドポイント
      ordering-module.ts      注文コンテキストの入口（compose、mapEndpoints）
      ordering-database.ts    注文の DB の代わり（状態・アウトボックス・処理済みメッセージを1つのトランザクションで）
      place-order/            ワークフローごとのインフラ（腐敗防止層、DTO、外部サービス、保存）
      apply-stock-reservation/ 在庫のイベントの受け取りと腐敗防止層
  catalog/
    contracts/                カタログが外に公開する契約（ProductSummary、CatalogQueries、ProductRegisteredDto）
    domain/
      common/                 型（simple-types.ts、catalog-types.ts）と権限・公開範囲のポリシー
      register-product/       製品の登録（コマンドのワークフロー）
      quote-price/            見積もり（クエリのワークフロー）
    infrastructure/           カタログの I/O、薄いクエリ、DTO の変換、組み立て、エンドポイント
  inventory/
    contracts/                在庫が外に公開するイベント
    domain/                   在庫の型とワークフロー（reserve-stock）
    infrastructure/           在庫の保存、注文のイベントの受け取り（腐敗防止層）、組み立て
  host/                       各コンテキストを組み立ててエンドポイントを登録し、アウトボックスの配信を始めるだけ
tests/
```

- フォルダー名は `src/<コンテキスト名>/<層>` にそろえる。ファイル名とフォルダー名は kebab-case。
- dependency-cruiser と ESLint の規則はこのパスで層を判定するので、名前を崩さない。
- ワークフローやポリシーがまだないコンテキストでも domain のフォルダーを作っておき、構成をそろえる（格上げするときにワークフローを足すだけで済む）。

## 依存の向き

| フォルダー | import してよいもの |
|---|---|
| `src/lib`、`src/shared-kernel` | `src/lib` だけ |
| `src/messaging` | `src/lib` と npm パッケージだけ（どのコンテキストにも依存しない） |
| `<ctx>/domain` | 自分の domain と `src/lib`、`src/shared-kernel` だけ（npm パッケージ、Node の組み込みモジュール、フレームワーク、messaging も不可） |
| `<ctx>/contracts` | 自分の contracts と `src/lib` だけ |
| `<ctx>/infrastructure` | 自分の domain と contracts、他のコンテキストの contracts、`src/lib`、`src/shared-kernel`、`src/messaging`、npm パッケージ |
| `host` | 各コンテキストの infrastructure と `src/messaging` |

- 他のコンテキストの domain や infrastructure は import しない。必要なものは相手の contracts に公開してもらう。
- contracts はドメインを import できないので、ドメイン型 → 契約の DTO の変換は infrastructure に置く。
- ワークフローのフォルダーの外からは `index.ts` だけを import する。`index.ts` は公開する型（`export type * from "./public-types"`）とワークフローの関数だけを出す。
- `src/lib` には Result や Brand のような、業務と関係ない純粋なライブラリだけを置く。業務の概念を置くと、全コンテキストの共有カーネルになってしまう。

## 何をどこに置くか

| 置くもの | 層 |
|---|---|
| 業務ルール（制約付きの型、状態ごとの型、コマンドとルールのあるクエリのワークフロー、ワークフローの依存の関数の型、権限・公開範囲のポリシー） | domain |
| 薄いクエリ（見てよいものを絞り込んで返すだけ。判定はドメインのポリシーで行う）（ルール11） | infrastructure |
| DB、外部 API、メール送信などの I/O | infrastructure |
| 他のコンテキストへの腐敗防止層（ルール12） | 使う側の infrastructure |
| 他のコンテキストのイベントを受け取るハンドラー、アウトボックスへの記録、処理済みメッセージの記録（ルール15） | infrastructure（アウトボックスや配信などの技術的な部品は `src/messaging`） |
| HTTP の入力・出力 DTO（zod のスキーマを含む）と、ドメイン型との変換（ルール8） | infrastructure |
| 組み立て（`compose`：依存を渡してワークフローを作る）とエンドポイント（`mapEndpoints`） | infrastructure の `<context>-module.ts` |
| 他のコンテキストに公開する DTO・関数のオブジェクトの型・イベント | contracts |
| 複数のコンテキストで使う、意味が完全に同じ小さな型（`ValidationError` など） | `src/shared-kernel`（ルール13。最初は使うコンテキストの `domain/common` に置き、2つ目のコンテキストで必要になったら移す。お手本では、カタログにワークフローを作ったときに移した） |

host（`app.ts`）は各コンテキストの `compose` と `mapEndpoints` を呼ぶだけにし、ロジックや組み立てを直接書かない。
他のコンテキストを必要とするコンテキストには、相手の `compose` の結果のうち contracts の形の部分（`catalog.queries` など）だけを渡す。

```ts
const catalog = CatalogModule.compose();
const ordering = OrderingModule.compose(catalog.queries);
```

エンドポイントがモジュールの読み込み時に定義されるフレームワーク（TanStack Start の `createServerFn` など）では、host に `composition.ts` を作って組み立て済みのサービスを export し、エンドポイントは host の薄い入口に置く（`references/brownfield-refactor.md` の手順5）。
2つのコンテキストが互いに問い合わせるときの組み立ての順番は `references/cross-context.md` の「両方向に問い合わせが必要なとき」。

## 新しいコンテキストを足すとき

1. `src/<ctx>/contracts`、`src/<ctx>/domain`、`src/<ctx>/infrastructure` を作る（業務ルールがなければ domain は空の `index.ts` だけ）。
2. `src/<ctx>/infrastructure/<ctx>-module.ts` に `compose` と `mapEndpoints` を作る。
3. host から `compose` と `mapEndpoints` を呼ぶ。
4. 依存の向きの検査は、フォルダー名が規則どおりなら自動で対象になる。`npm run lint:deps` で確かめる。

## 新しいワークフローを足すとき

1. 型を `src/<ctx>/domain/<workflow>/public-types.ts` と `internal-types.ts` に書く（`/dmmf-ts-design`）。
2. 実装を `implementation.ts` に書き、`index.ts` から公開する。
3. インフラの実装を `src/<ctx>/infrastructure/<workflow>/` に書く。
4. `<ctx>-module.ts` の `compose` で依存を渡してワークフローを組み立て、`<Ctx>Services` に足す。`mapEndpoints` にエンドポイントを足す。

## 大きくなったら

コンテキストや層ごとに npm workspaces のパッケージ（`@app/ordering-domain` など）に分けてもよい。
パッケージの `dependencies` で依存の向きを表せるので、規則がさらに強くなる。
その場合も名前と依存の向きは同じにそろえ、dependency-cruiser の規則をパッケージのパスに合わせて書き直す。
