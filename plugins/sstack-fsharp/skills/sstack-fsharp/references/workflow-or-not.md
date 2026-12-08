# ワークフローにするか、しないか（ルール11）

判断は「その処理にどれだけ業務ルールがあるか」で決める。**コマンドかクエリかは出発点（初期値）であって、結論ではない。**
実物は `examples/order-taking/src/Catalog.Domain/`（ワークフローは `RegisterProduct/`・`QuotePrice/`、薄いクエリは `ProductQueries.fs`）。
どの作り方でも、アプリケーションの振る舞い（何を読み、何を判断し、何を保存・返すか）は Domain に置き、Infrastructure には I/O の実装と変換だけを書く（ルール7）。

## 判断のしかた

| 処理 | 例 | 作り方 |
|---|---|---|
| コマンド（状態を変える） | 登録、変更、削除、承認、キャンセル | **ワークフロー**（原則）。ルールが少なければステップの少ない小さなワークフローでよい |
| ルールのあるクエリ | 見積もり、料金計算、資格の判定、制約のある検索条件 | **ワークフロー**。出力はイベントではなく読み取りの結果 |
| 見てよいものを絞り込んで返すだけのクエリ | 製品一覧、製品の詳細 | **薄いクエリ**。読み込みの関数を受け取る Domain の小さな関数。権限・公開範囲はドメインのポリシーを必ず通す |

### コマンドが原則ワークフローになる理由

業務のコマンドで「入力をそのまま保存するだけ」のものは、ほとんどない。例えばユーザーの追加や削除でも、次のようなルールがある。

| 実際にあるもの | sstack の部品 |
|---|---|
| 権限の確認（管理者だけ、所有者だけ、この状態のときだけ） | 操作している人（`Actor`）をコマンドに含め、ワークフローの最初のステップで判定する |
| 周辺のデータから見て実行してよいか（未完了の注文がある顧客は削除できない、など） | 依存（関数の型）で周辺の状態を受け取り、検証のステップで判定する |
| 保存 | 保存も依存（関数の型）にして、判断の後にワークフローの中で呼ぶ。保存の順番や条件を Infrastructure に書かない |
| 実行後のフック処理（通知、検索インデックスの更新など） | ワークフローの中で直接呼ばず、イベント（`ProductRegistered` など）を返し、受け取る側が処理する |

ワークフローにしないのは、本当にルールが何もない場合だけ。

```fsharp
// Catalog.Domain/RegisterProduct — 以前は「検証して保存するだけ」の CRUD だったものをワークフローにした
type RegisterProductCommand = { Actor: Actor; Product: UnvalidatedProduct }

[<RequireQualifiedAccess>]
type RegisterProductError =
    | NotAuthorized of reason: string
    | Validation of ValidationError
    | DuplicateProductCode of productCode: string

fun command ->
    asyncResult {
        do! authorize command.Actor                                          // 業務上の権限
        let! product = validateProduct command.Product |> Result.mapError RegisterProductError.Validation
        do! ensureUnique productCodeExists product.Code                      // 周辺のデータから見た判定
        let! saved = saveProduct product |> Async.map Ok                     // 保存もワークフローの中で（未登録のときだけ追加）
        do! ensureAdded product.Code saved                                   // 同時に進んだ登録に先を越されたら重複で終わる
        return { ProductRegistered.Product = product }                       // イベントを返す
    }
```

### クエリでもワークフローにする条件

次のどれかがあれば、クエリでもワークフローにする。「クエリだからワークフローにしない」という判断はしない。
- 入力の検証が必要（検索条件の組み合わせの制約、件数の上限など）
- 業務上の計算や判定がある（見積もり、料金計算、割引、資格や与信の判定など）
- 失敗のしかたが複数あり、呼び出し側に区別して返したい（検証エラー、見つからない、権限がない、など）
- 複数のステップを順に行う

クエリのワークフローの形は、コマンドとほぼ同じ。違いは、出力がイベントではなく読み取りの結果であることと、状態を変えないこと。

```fsharp
// Catalog.Domain/QuotePrice — クエリだが、検証・見積もれる製品か・割引のルールがあるのでワークフロー
// 見積もりは誰が頼んでも同じなので、入力に操作する人（Actor）を含めない
type QuotePriceQuery = { Lines: UnvalidatedQuoteLine list }

[<RequireQualifiedAccess>]
type QuotePriceError =
    | Validation of ValidationError
    | ProductNotFound of productCode: string

type FindProduct = CatalogProductCode -> Product option          // 依存（読み込み）
type QuotePriceWorkflow = QuotePriceQuery -> Result<PriceQuote, QuotePriceError>

fun query ->
    result {
        let! unvalidatedLines = ensureNotEmpty query.Lines   // 空なら検証エラー。1つ以上なら NonEmptyList（ルール3）
        let! lines = unvalidatedLines |> NonEmptyList.traverseResultM (priceLine findProduct)   // 公開中の製品だけ（isOrderable）
        return createQuote lines   // 小計が 1000 以上なら 5% 引き（0.01 未満は切り捨て）
    }
```

### 薄いクエリ

「見てよいものを絞り込んで返すだけ」のクエリは、状態の遷移も計算もないので、ワークフローの仕組み（状態ごとの型、Result のパイプライン、ファイルの分割）はあまり役に立たない。読み込みの関数を受け取る小さな関数として、Domain に1ファイルで書けばよい。
ただし**ルールがないわけではない**。権限による絞り込み、公開・非公開、テナントの分離、個人情報のマスクなどは、ほとんどの読み取りにある。「何を返すか」もアプリケーションの振る舞いなので、Infrastructure には書かない。

- 「誰が何を見てよいか」はドメインの純粋関数（ポリシー）として書き、テストする。
- 薄いクエリは Domain に置き、そのポリシーを使って絞り込む。Infrastructure には読み込みの実装と DTO への変換だけを書く。
- 画面向けのクエリは操作している人（`Actor`）を必ず受け取り、ポリシーを通さずにデータを返す入口を作らない。

```fsharp
// Catalog.Domain/Common/ProductAccessPolicy.fs — ポリシーはドメインの純粋関数
let canView (actor: Actor) (visibility: ProductVisibility) : bool = ...

// Catalog.Domain/ProductQueries.fs — 薄いクエリも Domain に。読み込みは関数で受け取る
type LoadProducts = unit -> Product list

let listVisible (loadProducts: LoadProducts) (actor: Actor) : Product list =
    loadProducts () |> List.filter (fun product -> ProductAccessPolicy.canView actor product.Visibility)

// Catalog.Infrastructure/CatalogModule.fs — Infrastructure は読み込みの実装を部分適用し、DTO に変換するだけ
ListProducts = Catalog.Domain.ProductQueries.listVisible (ProductStorage.loadProducts store)
Results.Ok(catalog.ListProducts(ActorResolver.fromRequest request) |> List.map CatalogHttpDtos.fromProduct |> List.toArray)
```

- 画面のために複数のコンテキストの情報を合わせたいときは、画面用の BFF やクエリ専用の層で、各コンテキストの Contracts のクエリ結果を組み合わせる。ドメインのワークフロー同士をつながない。
- 本番の DB で件数が多く、ポリシーの条件を SQL の WHERE に入れたい場合は、ドメインにポリシーから条件（見てよい公開範囲の一覧など）を作る関数を置き、読み込みの関数がその条件を受け取る形にする。条件の定義はドメインに置き、テストでポリシーと一致することを確かめる。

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
| 薄いクエリは Infrastructure に書けばよい | 何を返すかもアプリケーションの振る舞い。Domain の小さな関数にし、Infrastructure は読み込みの実装と変換だけにする |
| ワークフローはイベントを返し、保存は呼び出し側がする | 保存も依存の関数にしてワークフローの中で呼ぶ。呼べば保存まで終わる形にする |
| 権限の確認は入口でやればよい | 業務上の権限はドメインのルール。ワークフローやポリシーで判定する |
| 実行後のフック処理はワークフローの最後で呼べばよい | イベントを返し、受け取る側で処理する |
