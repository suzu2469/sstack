# ワークフローにするか、しないか（ルール11）

判断は「その処理にどれだけ業務ルールがあるか」で決める。**コマンドかクエリかは出発点（初期値）であって、結論ではない。**
実物は `examples/order-taking/src/catalog/domain/`（ワークフローは `register-product/`・`quote-price/`、薄いクエリは `product-queries.ts`）。
どの作り方でも、アプリケーションの振る舞い（何を読み、何を判断し、何を保存・返すか）は domain に置き、infrastructure には I/O の実装と変換だけを書く（ルール7）。
コード例は、お手本の `src/lib/result.ts`（`ok`、`err`、`mapError`、`traverse`、`traverseNonEmpty`）を使い、`if (!x.ok) return x;` で早期リターンする書き方にしている。

## 判断のしかた

| 処理 | 例 | 作り方 |
|---|---|---|
| コマンド（状態を変える） | 登録、変更、削除、承認、キャンセル | **ワークフロー**（原則）。ルールが少なければステップの少ない小さなワークフローでよい |
| ルールのあるクエリ | 見積もり、料金計算、資格の判定、制約のある検索条件 | **ワークフロー**。出力はイベントではなく読み取りの結果 |
| 見てよいものを絞り込んで返すだけのクエリ | 製品一覧、製品の詳細 | **薄いクエリ**。読み込みの関数を受け取る domain の小さな関数。権限・公開範囲はドメインのポリシーを必ず通す |

### コマンドが原則ワークフローになる理由

業務のコマンドで「入力をそのまま保存するだけ」のものは、ほとんどない。例えばユーザーの追加や削除でも、次のようなルールがある。

| 実際にあるもの | sstack の部品 |
|---|---|
| 権限の確認（管理者だけ、所有者だけ、この状態のときだけ） | 操作している人（`actor`）をコマンドに含め、ワークフローの最初のステップで判定する |
| 周辺のデータから見て実行してよいか（未完了の注文がある顧客は削除できない、など） | 依存（関数の型）で周辺の状態を受け取り、検証のステップで判定する |
| 保存 | 保存も依存（関数の型）にして、判断の後にワークフローの中で呼ぶ。保存の順番や条件を infrastructure に書かない |
| 実行後のフック処理（通知、検索インデックスの更新など） | ワークフローの中で直接呼ばず、イベント（`{ kind: "ProductRegistered" }` など）を返し、受け取る側が処理する |

ワークフローにしないのは、本当にルールが何もない場合だけ。

```ts
// src/catalog/domain/register-product — 以前は「検証して保存するだけ」の CRUD だったものをワークフローにした
export type RegisterProductCommand = { readonly actor: Actor; readonly product: UnvalidatedProduct };

export type RegisterProductError =
  | { readonly kind: "NotAuthorized"; readonly reason: string }
  | { readonly kind: "Validation"; readonly error: ValidationError }
  | { readonly kind: "DuplicateProductCode"; readonly productCode: CatalogProductCode };

export const registerProduct =
  (deps: RegisterProductDependencies): RegisterProductWorkflow =>
  async (command) => {
    const authorized = authorize(command.actor);                    // 業務上の権限
    if (!authorized.ok) return authorized;
    const product = mapError(toValidationError)(validateProduct(command.product));
    if (!product.ok) return product;
    const unique = ensureUnique(deps.productCodeExists, product.value); // 周辺のデータから見た判定
    if (!unique.ok) return unique;
    // 保存もワークフローの中で。まだ登録されていないときだけ追加し（DB の一意制約）、
    // 先を越されていたら DuplicateProductCode、追加できたら ProductRegistered（イベント）を返す
    return toRegistration(unique.value, await deps.saveProduct(unique.value));
  };
```

### クエリでもワークフローにする条件

次のどれかがあれば、クエリでもワークフローにする。「クエリだからワークフローにしない」という判断はしない。
- 入力の検証が必要（検索条件の組み合わせの制約、件数の上限など）
- 業務上の計算や判定がある（見積もり、料金計算、割引、資格や与信の判定など）
- 失敗のしかたが複数あり、呼び出し側に区別して返したい（検証エラー、見つからない、権限がない、など）
- 複数のステップを順に行う

クエリのワークフローの形は、コマンドとほぼ同じ。違いは、出力がイベントではなく読み取りの結果であることと、状態を変えないこと。

```ts
// src/catalog/domain/quote-price — クエリだが、検証・見積もれる製品かの判定・割引のルールがあるのでワークフロー
// 見積もりは誰が頼んでも同じなので、入力に操作する人（actor）を含めない（非公開の製品は誰にも見積もれない）
export type QuotePriceQuery = { readonly lines: readonly UnvalidatedQuoteLine[] };

export type QuotePriceError =
  | { readonly kind: "Validation"; readonly error: ValidationError }
  | { readonly kind: "ProductNotFound"; readonly productCode: string };

export type FindProduct = (productCode: CatalogProductCode) => Product | undefined;   // 依存（読み込み）
export type QuotePriceWorkflow = (query: QuotePriceQuery) => Result<PriceQuote, QuotePriceError>;

export const quotePrice =
  (findProduct: FindProduct): QuotePriceWorkflow =>
  (query) => {
    const lines = ensureNotEmpty(query.lines);
    if (!lines.ok) return lines;
    const quoteLines = traverseNonEmpty(lines.value, priceLine(findProduct));   // 公開中の製品だけを見積もる
    if (!quoteLines.ok) return quoteLines;
    return ok(createQuote(quoteLines.value));   // 小計が 1000 以上なら 5% 引き（0.01 未満は切り捨て）
  };
```

### 薄いクエリ

「見てよいものを絞り込んで返すだけ」のクエリは、状態の遷移も計算もないので、ワークフローの仕組み（状態ごとの型、Result のパイプライン、ファイルの分割）はあまり役に立たない。読み込みの関数を受け取る小さな関数として、domain に1ファイルで書けばよい。
ただし**ルールがないわけではない**。権限による絞り込み、公開・非公開、テナントの分離、個人情報のマスクなどは、ほとんどの読み取りにある。「何を返すか」もアプリケーションの振る舞いなので、infrastructure には書かない。

- 「誰が何を見てよいか」はドメインの純粋関数（ポリシー）として書き、テストする。
- 薄いクエリは domain に置き、そのポリシーを使って絞り込む。infrastructure には読み込みの実装と DTO への変換だけを書く。
- 画面向けのクエリは操作している人（`actor`）を必ず受け取り、ポリシーを通さずにデータを返す入口を作らない。

```ts
// src/catalog/domain/common/product-access-policy.ts — ポリシーはドメインの純粋関数
export const ProductAccessPolicy = {
  canView: (actor: Actor, visibility: ProductVisibility): boolean => { ... },
} as const;

// src/catalog/domain/product-queries.ts — 薄いクエリも domain に。読み込みは依存の関数で受け取る
export type LoadProducts = () => readonly Product[];

export const listVisibleProducts =
  (loadProducts: LoadProducts) =>
  (actor: Actor): readonly Product[] =>
    loadProducts().filter((product) => ProductAccessPolicy.canView(actor, product.visibility));

// src/catalog/infrastructure/catalog-module.ts — infrastructure は読み込みの実装を渡し、DTO に変換するだけ
listProducts: listVisibleProducts(loadProducts(store)),
app.get("/products", (c) => c.json(catalog.listProducts(actorFrom(...)).map(toProductListItem)));
```

- 画面のために複数のコンテキストの情報を合わせたいときは、画面用の BFF やクエリ専用の層で、各コンテキストの contracts のクエリ結果を組み合わせる。ドメインのワークフロー同士をつながない。
- 本番の DB で件数が多く、ポリシーの条件を SQL の WHERE に入れたい場合は、ドメインにポリシーから条件（見てよい公開範囲の一覧など）を作る関数を置き、読み込みの依存がその条件を受け取る形にする。条件の定義はドメインに置き、テストでポリシーと一致することを確かめる。

## 権限の置き場所

| 権限の種類 | 例 | 置き場所 |
|---|---|---|
| 粗い権限 | 「ログインしていればこの API を呼べる」「管理者ロールだけが管理画面の API を呼べる」 | 入口（エンドポイントの認可） |
| 業務上の権限 | 「カタログ管理者だけが製品を登録できる」「所有者だけがキャンセルできる」「発送前だけ変更できる」 | ワークフローやポリシー。操作している人をコマンドやクエリの入力に含める |

## 格上げの合図

薄く作ったクエリ（や、ルールが何もなかったコマンド）に次のような変化が出てきたら、ワークフローに格上げする。
- 入力の検証や、業務上の計算・判定が入ってきた
- 状態（下書き → 公開 → 終了 など）によって、できる操作や見えるものが変わるようになった
- 処理の結果を他のコンテキストに知らせる必要が出てきた（イベント）
- `if` による条件分岐が増え、どの組み合わせが正しいのか分かりにくくなった

## よくある誤解

| 誤解 | 正しくは |
|---|---|
| クエリはワークフローにしない | クエリでもルールがあればワークフローにする（見積もりなど） |
| コマンドは大きなワークフローにしなければならない | ルールが少なければ、ステップの少ない小さなワークフローでよい |
| 薄いクエリにはルールがない | 権限・公開範囲などのルールは、薄いクエリでもドメインのポリシーで必ず判定する |
| 薄いクエリは infrastructure に書けばよい | 何を返すかもアプリケーションの振る舞い。domain の小さな関数にし、infrastructure は読み込みの実装と変換だけにする |
| ワークフローはイベントを返し、保存は呼び出し側がする | 保存も依存の関数にしてワークフローの中で呼ぶ。呼べば保存まで終わる形にする |
| 権限の確認は入口でやればよい | 業務上の権限はドメインのルール。ワークフローやポリシーで判定する |
| 実行後のフック処理はワークフローの最後で呼べばよい | イベントを返し、受け取る側で処理する |
