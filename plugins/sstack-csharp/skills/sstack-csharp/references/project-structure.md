# プロジェクト構成と依存の向き（ルール14）

境界づけられたコンテキストごとに、同じ3層のプロジェクトを作る。
ワークフローを使うコンテキストも使わないコンテキストも層の役割は同じで、違いは Domain 層の厚さ（ワークフローやポリシーの量）だけにする。
実物は `examples/order-taking/`。

## 構成

```
src/
  Messaging/                 アウトボックスと配信の技術的な部品（業務の概念は置かない。ルール15）
  SharedKernel/              複数のコンテキストで意味が完全に同じ小さな型（Result、ValidationError、ConstrainedType）
  Ordering.Contracts/        注文が外に公開する契約（イベントの DTO など）
  Ordering.Domain/           注文の型とワークフロー（読み込み → 判断 → 保存まで。I/O は依存の delegate を通す）
  Ordering.Infrastructure/   依存の実装（OrderStore など）、腐敗防止層、DTO の変換、DI の登録、エンドポイント
  Catalog.Contracts/         カタログが外に公開する契約（ProductSummary、ICatalogQueries）
  Catalog.Domain/            カタログの型、ワークフロー（製品の登録、見積もり）、薄いクエリ（Queries）、権限・公開範囲のポリシー
  Catalog.Infrastructure/    保存・読み込みの実装、DTO の変換、DI の登録、エンドポイント
  Inventory.Contracts/       在庫が外に公開する契約（StockReservedDto など）
  Inventory.Domain/          在庫の型とワークフロー（ReserveStock）
  Inventory.Infrastructure/  保存・読み込みの実装、注文のイベントの受け取り（腐敗防止層）、DI の登録
  Host/                      各コンテキストの登録とエンドポイントを呼ぶだけ
```

名前は `<コンテキスト名>.<層>` にそろえる。名前空間もプロジェクト名と同じにする（`Ordering.Domain.PlaceOrder` など）。

## 依存の向き

| プロジェクト | 参照してよいもの |
|---|---|
| `SharedKernel` | なし |
| `Messaging` | なし（技術的な部品。どのコンテキストにも依存しない） |
| `X.Domain` | `SharedKernel` だけ（フレームワークや I/O にも依存しない） |
| `X.Contracts` | なし |
| `X.Infrastructure` | 自分の `X.Domain` と `X.Contracts`、他のコンテキストの `Y.Contracts`、`SharedKernel`、`Messaging` |
| `Host` | 各コンテキストの `X.Infrastructure` と `Messaging` |

- 他のコンテキストの `Domain` や `Infrastructure` は参照しない。必要なものは相手の `Contracts` に公開してもらう。
- `Contracts` はドメインを参照できないので、ドメイン型 → 契約の DTO の変換は `Infrastructure` に置く。

## 何をどこに置くか

| 置くもの | 層 |
|---|---|
| アプリケーションの振る舞い（制約付きの型、状態ごとの型、コマンドとルールのあるクエリのワークフロー、ワークフローの依存の delegate 型、権限・公開範囲のポリシー）。ワークフローは読み込み → 判断 → 保存までを行う（ルール7） | Domain |
| 薄いクエリ（見てよいものを絞り込んで返すだけ。読み込みを受け取る小さな関数。判定はドメインのポリシーで行う）（ルール11） | Domain（`Queries/`） |
| 依存の delegate に合うメソッドの実装（DB の読み書き、外部 API、メール送信などの I/O）。「どう読み書きするか」だけで、何をいつ保存するかは書かない | Infrastructure |
| 他のコンテキストへの腐敗防止層（ルール12） | 使う側の Infrastructure |
| 他のコンテキストのイベントを受け取るハンドラー（変換・重複の除外・ワークフローの呼び出しだけ）、アウトボックスへの記録、処理済みメッセージの記録（ルール15） | Infrastructure（技術的な部品は `Messaging`） |
| HTTP の入力・出力 DTO と、ドメイン型との変換（ルール8） | Infrastructure |
| DI の登録（`AddOrdering()`）とエンドポイント（`MapOrderingEndpoints()`） | Infrastructure の `<Context>Module.cs` |
| ワークフローごとの登録（`AddPlaceOrderWorkflow()`） | Infrastructure の `<Workflow>/<Workflow>CompositionRoot.cs`（`AddOrdering()` から呼ぶ） |
| 他のコンテキストに公開する DTO・インターフェース・イベント | Contracts |
| 複数のコンテキストで使う、意味が完全に同じ小さな型（`Result`、`ValidationError` など） | `SharedKernel`（ルール13。最初は使うコンテキストの `Domain/Common` に置き、2つ目のコンテキストで必要になったら移す。お手本では、カタログにワークフローを作ったときに移した） |

Host（`Program.cs`）は各コンテキストの `Add<Context>()` と `Map<Context>Endpoints()` を呼ぶだけにし、ロジックや登録を直接書かない。

## 新しいコンテキストを足すとき

1. `X.Contracts`、`X.Domain`、`X.Infrastructure` の3つを作る。
2. `X.Infrastructure` に `XModule.cs`（`AddX()`、`MapXEndpoints()`）を作る。
3. `Host` から `X.Infrastructure` を参照し、`AddX()` と `MapXEndpoints()` を呼ぶ。
4. アーキテクチャテストに `X` の各層を追加する。

## 新しいワークフローを足すとき

1. 型とワークフローを `X.Domain/<Workflow>/` に書く（`/sstack-cs-design`）。
2. インフラの実装と `<Workflow>CompositionRoot.cs` を `X.Infrastructure/<Workflow>/` に書く。
3. `XModule.AddX()` から `Add<Workflow>Workflow()` を呼び、`MapXEndpoints()` にエンドポイントを足す。

## 小規模な場合の省略

コンテキストが小さいうちは、1つのプロジェクトの中で `Domain/`、`Infrastructure/`、`Contracts/` のフォルダーと名前空間に分け、依存の向きはアーキテクチャテストで守ってもよい。
その場合も名前空間は `X.Domain`、`X.Infrastructure`、`X.Contracts` にそろえ、後からプロジェクトに分けられるようにしておく。

## アーキテクチャテスト

依存の向きは NetArchTest で検査する（`tests/OrderTaking.Tests/ArchitectureTests.cs`）。

```csharp
// Domain はフレームワーク、I/O、他の層、他のコンテキストに依存しない
AssertNoDependency(OrderingDomain, "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "System.IO", ...);
AssertNoDependency(OrderingDomain, "Ordering.Contracts", "Ordering.Infrastructure", "Catalog");

// Contracts はどこにも依存しない
AssertNoDependency(OrderingContracts, "Ordering.Domain", "Ordering.Infrastructure", "Catalog");

// Infrastructure は他のコンテキストの Contracts にだけ依存する
AssertNoDependency(OrderingInfrastructure, "Catalog.Domain", "Catalog.Infrastructure");
```
