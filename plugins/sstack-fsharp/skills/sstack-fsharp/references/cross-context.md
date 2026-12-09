# ワークフローやドメイン（コンテキスト）をまたぐ依存

実物は `examples/order-taking/src/Ordering.Infrastructure/CatalogAdapter.fs`（注文 → カタログ）。

## 原則

- **ワークフローから別のワークフローを呼ばない。** ワークフローは「コマンドを受けてイベントを返す入口」。入口から別の入口を呼ぶと、エラー型・イベント・トランザクションの境界が絡み合う。
- **別のコンテキストの内部（型、リポジトリ、テーブル）を直接使わない。**
- **使う側が「自分に必要なもの」を自分の言葉で関数の型として宣言し、自分の Infrastructure 層の腐敗防止層で、相手の Contracts につなぐ。**

## 同じコンテキストの中で共有したいとき

| 共有したいもの | どうするか |
|---|---|
| 複数のワークフローで使う型（`EmailAddress`、`CustomerId` など） | ワークフロー専用の型ファイルから、そのコンテキストの `Common` に移す（`.fsproj` のコンパイル順も前に移す） |
| 共通の処理（住所の検証、金額の計算など） | ワークフローを呼ぶのではなく、`Common` のモジュールの純粋関数に切り出し、両方のワークフローから使う |
| 共通の依存（製品の存在確認など） | 関数の型を `Common` に移し、両方のワークフローの引数にする |

```fsharp
// Common/AddressValidation.fs — 2つのワークフローで使う検証を純粋関数として切り出す
module Ordering.Domain.Common.AddressValidation

let toAddress (CheckedAddress address) : Result<Address, ValidationError> = ...
```

## 別のコンテキストのものを使いたいとき

例：注文コンテキストのワークフローが、カタログ コンテキストの製品情報を使う。

### 1. 使う側（注文）が、必要なものを自分の言葉で宣言する

```fsharp
// 注文コンテキストの PublicTypes.fs
type CheckProductCodeExists = ProductCode -> bool
type GetProductPrice = ProductCode -> Price
```

- 型は注文の言葉（`ProductCode`、`Price`）で書く。カタログの型（`ProductSummary`）は出てこない。
- 必要なものだけを宣言する。「カタログのリポジトリ全体」を受け取らない。

### 2. 提供する側（カタログ）は、Contracts に公開契約を用意する

```fsharp
// Catalog.Contracts — 他のコンテキストはこのプロジェクトだけを参照する
type ProductSummary = { ProductCode: string; Name: string; UnitPrice: decimal }

/// 公開する問い合わせ（関数のレコード）
type CatalogQueries =
    { /// 注文できる（公開中の）製品を探す
      FindOrderableByCode: string -> ProductSummary option }

// Catalog.Domain/ProductQueries.fs — 何を返すか（注文できる製品だけ）はカタログの Domain が決める
let findOrderable (loadProduct: LoadProduct) (productCode: CatalogProductCode) : Product option = ...

// Catalog.Infrastructure/CatalogContract.fs — 契約の形との変換だけ
let queries (findOrderable: CatalogProductCode -> Product option) : CatalogQueries =
    { FindOrderableByCode = fun productCode -> ... }   // 製品コードを検証 → findOrderable → ProductSummary に変換
```

### 3. 使う側の Infrastructure 層の腐敗防止層でつなぐ

```fsharp
// Ordering.Infrastructure — Catalog.Contracts だけを参照し、注文の関数の型に合わせて変換する
module CatalogAdapter =
    let checkProductCodeExists (catalog: CatalogQueries) : CheckProductCodeExists =
        fun productCode -> catalog.FindOrderableByCode(ProductCode.value productCode) |> Option.isSome

    let getProductPrice (catalog: CatalogQueries) : GetProductPrice =
        fun productCode -> ...

// 合成ルート（Ordering.Infrastructure の OrderingModule.compose、部分適用）
let compose (catalog: CatalogQueries) : OrderingServices =
    { PlaceOrder =
        Implementation.placeOrder
            (CatalogAdapter.checkProductCodeExists catalog)
            FakeAddressService.check
            (CatalogAdapter.getProductPrice catalog)
            ... }

// Host — 他のコンテキストには Contracts の形だけを渡す
let catalog = CatalogModule.compose ()
let ordering = OrderingModule.compose catalog.Queries
```

- 注文のドメインはカタログを知らず、カタログも注文を知らない。注文の Infrastructure が参照するのはカタログの Contracts だけ。
- カタログ側の契約が変わっても、直すのは腐敗防止層だけで済む。
- 相手の Contracts（公開する関数のレコード、公開 DTO）につなぐ。コンテキストが別のサービスに分かれているなら、Contracts の実装を HTTP クライアントにすればよく、使う側は変わらない。相手のテーブルを直接読むのは最後の手段。

## 処理の結果を別のコンテキストに知らせたいとき

呼び出しではなくイベントで知らせる。ワークフローが返したイベント（`OrderPlaced`、`BillableOrderPlaced` など）を、Infrastructure 層で Contracts のイベント DTO（`Ordering.Contracts`）に変換してメッセージングなどで届け、相手が自分のワークフローを起動する。
相手は送る側の Contracts だけを参照する。ドメイン型（判別共用体など）をそのまま渡さない。

## 型の重複と DRY

- カタログの「製品」と注文の「製品」のように、コンテキストごとに似た型ができるのは**重複ではなく意図的なもの**。名前が同じでも意味と変わる理由が違うので、共有すると片方の都合でもう片方が壊れる。
- DRY は「同じ知識を2か所に書かない」こと。「似たコードを1つにまとめる」ことではない。
- コンテキストをまたいで共有するのは、本当に意味が同じ小さな型（`EmailAddress` など）だけにして、共有カーネルとして変更を慎重に扱う。

## Common を肥大化させない

`Common` は「そのコンテキストの中で、複数のワークフローが使うもの」の置き場。システム全体の共通置き場ではない。
何もしなければ大きくなるので、次の運用で抑える。`Common` が大きくなってきたこと自体を、設計を見直すサインとして扱う。

| タイミング | すること |
|---|---|
| 新しい型や関数を書くとき | まず使うワークフローの中に置く |
| 2つ目のワークフローで同じものが必要になったとき | `Common` に移す。移す先は概念の名前のファイル（`Common/Addressing.fs` など） |
| 共通の関数に、ワークフローごとの分岐（フラグ引数など）が入り始めたとき | 共通化をやめ、それぞれのワークフローに戻す |
| 1つのワークフローでしか使われなくなったとき | そのワークフローに戻す |
| `Common` のファイルが 300 行を超えたとき | 概念ごとにファイルを分ける |
| 名前を付けにくいものが溜まってきたとき | まだ見つかっていないドメインの概念がないか、ドメインエキスパートと話す |
| 特定の概念（価格計算など）ばかり増え続けるとき | その概念を別のコンテキストに切り出し、元のコンテキストからは腐敗防止層経由で使う |

```
Common/
  SimpleTypes.fs        // 制約付きの単純型（小さく安定しているので集めてよい）
  Addressing.fs         // 住所に関する型と純粋関数
  Pricing.fs            // 価格計算に関する型と純粋関数
  Utils.fs              // ✗ 何でも入る名前は付けない
```

## アーキテクチャテスト

コンテキスト同士が Contracts 以外で依存していないことをテストで確かめる（詳細は `references/project-structure.md`）。

```fsharp
// 注文の Domain はカタログに依存しない
assertNoDependency orderingDomain [ "Ordering.Contracts"; "Ordering.Infrastructure"; "Catalog" ]
// 注文の Infrastructure はカタログの Contracts にだけ依存する
assertNoDependency orderingInfrastructure [ "Catalog.Domain"; "Catalog.Infrastructure" ]
```
