# プロジェクト構成と依存の向き（ルール14）

境界づけられたコンテキストごとに、同じ3層のプロジェクトを作る。
ワークフローを使うコンテキストも使わないコンテキストも層の役割は同じで、違いは Domain 層の厚さ（ワークフローやポリシーの量）だけにする。
実物は `examples/order-taking/`。

## 構成

```
src/
  Messaging/                 アウトボックスと配信の技術的な部品（業務の概念は置かない。ルール15）
  SharedKernel/              複数のコンテキストで意味が完全に同じ小さな型（ValidationError、ConstrainedType、NonEmptyList）
  Ordering.Contracts/        注文が外に公開する契約（イベントの DTO など）
  Ordering.Domain/           注文の型とワークフロー（読み込み → 判断 → 保存まで。I/O は依存の関数を通す）
  Ordering.Infrastructure/   依存の実装（OrderStorage など）、腐敗防止層、DTO の変換、組み立て、エンドポイント
  Catalog.Contracts/         カタログが外に公開する契約（ProductSummary、CatalogQueries）
  Catalog.Domain/            カタログの型、ワークフロー（製品の登録、見積もり）、薄いクエリ（ProductQueries）、権限・公開範囲のポリシー
  Catalog.Infrastructure/    保存・読み込みの実装、DTO の変換、組み立て、エンドポイント
  Inventory.Contracts/       在庫が外に公開する契約（StockReservedDto など）
  Inventory.Domain/          在庫の型とワークフロー（ReserveStock）
  Inventory.Infrastructure/  保存・読み込みの実装、注文のイベントの受け取り（腐敗防止層）、組み立て
  Host/                      各コンテキストを組み立ててエンドポイントを登録するだけ
```

名前は `<コンテキスト名>.<層>` にそろえる。名前空間やモジュールもプロジェクト名から始める（`Ordering.Domain.PlaceOrder.Implementation` など）。
F# のプロジェクトにはソースファイルが1つ以上必要なので、まだ空の Domain を作るときはプレースホルダーのファイルを1つ置く。

## 依存の向き

| プロジェクト | 参照してよいもの |
|---|---|
| `SharedKernel` | なし |
| `Messaging` | なし（技術的な部品。どのコンテキストにも依存しない） |
| `X.Domain` | `SharedKernel` だけ（フレームワークや I/O にも依存しない。FsToolkit.ErrorHandling などの純粋なライブラリは可） |
| `X.Contracts` | なし |
| `X.Infrastructure` | 自分の `X.Domain` と `X.Contracts`、他のコンテキストの `Y.Contracts`、`SharedKernel`、`Messaging` |
| `Host` | 各コンテキストの `X.Infrastructure` と `Messaging` |

- 他のコンテキストの `Domain` や `Infrastructure` は参照しない。必要なものは相手の `Contracts` に公開してもらう。
- `Contracts` はドメインを参照できないので、ドメイン型 → 契約の DTO の変換は `Infrastructure` に置く。

## 何をどこに置くか

| 置くもの | 層 |
|---|---|
| アプリケーションの振る舞い（制約付きの型、状態ごとの型、コマンドとルールのあるクエリのワークフロー、ワークフローの依存の関数の型、権限・公開範囲のポリシー）。ワークフローは読み込み → 判断 → 保存までを行う（ルール7） | Domain |
| 薄いクエリ（見てよいものを絞り込んで返すだけ。読み込みを受け取る小さな関数。判定はドメインのポリシーで行う）（ルール11） | Domain |
| 依存の関数の実装（DB の読み書き、外部 API、メール送信などの I/O）。「どう読み書きするか」だけで、何をいつ保存するかは書かない | Infrastructure |
| 他のコンテキストへの腐敗防止層（ルール12） | 使う側の Infrastructure |
| 他のコンテキストのイベントを受け取るハンドラー（変換・トランザクションの開始・重複の除外・ワークフローの呼び出しだけ）、アウトボックスへの記録、処理済みメッセージの記録（ルール15） | Infrastructure（技術的な部品は `Messaging`） |
| HTTP の入力・出力 DTO と、ドメイン型との変換（ルール8） | Infrastructure |
| 組み立て（`compose`：依存の部分適用）とエンドポイント（`mapEndpoints`） | Infrastructure の `<Context>Module.fs` |
| 他のコンテキストに公開する DTO・関数のレコード・イベント | Contracts |
| 複数のコンテキストで使う、意味が完全に同じ小さな型（`ValidationError` など） | `SharedKernel`（ルール13。最初は使うコンテキストの `Domain/Common` に置き、2つ目のコンテキストで必要になったら移す。Result とその合成は FsToolkit.ErrorHandling を使う） |

Host（`Program.fs`）は各コンテキストの `compose` と `mapEndpoints` を呼ぶだけにし、ロジックや組み立てを直接書かない。
他のコンテキストを必要とするコンテキストには、相手の `compose` の結果のうち Contracts の形の部分（`catalog.Queries` など）だけを渡す。

```fsharp
let catalog = CatalogModule.compose ()
let ordering = OrderingModule.compose catalog.Queries
```

## 新しいコンテキストを足すとき

1. `X.Contracts`、`X.Domain`、`X.Infrastructure` の3つを作る（ワークフローやポリシーがまだなければ `X.Domain` はプレースホルダーだけ）。
2. `X.Infrastructure` に `XModule.fs`（`compose`、`mapEndpoints`）を作る。`.fsproj` では最後にコンパイルする。
3. `Host` から `X.Infrastructure` を参照し、`compose` と `mapEndpoints` を呼ぶ。
4. アーキテクチャテストに `X` の各層を追加する。

## 新しいワークフローを足すとき

1. 型とワークフローを `X.Domain/<Workflow>/` に書く（`/sstack-fs-design`）。`.fsproj` のコンパイル順にも追加する。
2. インフラの実装を `X.Infrastructure` に書く。
3. `XModule.compose` で依存を部分適用してワークフローを組み立て、`XServices` レコードに足す。`mapEndpoints` にエンドポイントを足す。

## 小規模な場合の省略

コンテキストが小さいうちは、1つのプロジェクトの中で `Domain/`、`Infrastructure/`、`Contracts/` のフォルダーと名前空間に分け、依存の向きはアーキテクチャテストで守ってもよい。
その場合も名前空間は `X.Domain`、`X.Infrastructure`、`X.Contracts` にそろえ、`.fsproj` のコンパイル順も Contracts → Domain → Infrastructure にして、後からプロジェクトに分けられるようにしておく。

## アーキテクチャテスト

依存の向きは NetArchTest で検査する（`tests/OrderTaking.Tests/ArchitectureTests.fs`）。

```fsharp
// Domain はフレームワーク、I/O、他の層、他のコンテキストに依存しない
assertNoDependency orderingDomain [ "Microsoft.AspNetCore"; "Microsoft.EntityFrameworkCore"; "System.IO" ]
assertNoDependency orderingDomain [ "Ordering.Contracts"; "Ordering.Infrastructure"; "Catalog" ]

// Contracts はどこにも依存しない
assertNoDependency orderingContracts [ "Ordering.Domain"; "Ordering.Infrastructure"; "Catalog" ]

// Infrastructure は他のコンテキストの Contracts にだけ依存する
assertNoDependency orderingInfrastructure [ "Catalog.Domain"; "Catalog.Infrastructure" ]
```
