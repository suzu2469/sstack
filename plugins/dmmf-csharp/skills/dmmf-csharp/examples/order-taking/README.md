# OrderTaking — 『Domain Modeling Made Functional』の注文ワークフローを C# 15 で書いたお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、C# 15 の `union` 型で書き直したものです。
注文とカタログの2つのコンテキストがあり、どちらも同じ3層構成にしています。
注文は本のワークフロー、カタログは「製品の登録（コマンドのワークフロー）」「見積もり（クエリのワークフロー）」「製品一覧（ポリシーを通す薄いクエリ）」の3種類を示しています（ルール11）。
コーディングエージェントには「新しいコードはこのリポジトリに倣って書くこと」と指示して使います。

## 必要なもの

- .NET 11 SDK（C# 15）

```sh
dotnet test tests/OrderTaking.Tests
dotnet run --project src/Host
```

## プロジェクト構成（ルール14）

```
src/
  SharedKernel/              複数のコンテキストで意味が完全に同じ小さな型（Result、ValidationError、ConstrainedType）
  Ordering.Contracts/        注文が外に公開する契約（イベントの DTO）
  Ordering.Domain/           注文の純粋な型とワークフロー（業務ルールはここだけ）
  Ordering.Infrastructure/   外部サービス、カタログへの腐敗防止層、DTO の変換、DI の登録、エンドポイント
  Catalog.Contracts/         カタログが外に公開する契約（ProductSummary、ICatalogQueries、ProductRegisteredDto）
  Catalog.Domain/            カタログの型、ワークフロー（RegisterProduct、QuotePrice）、権限・公開範囲のポリシー
  Catalog.Infrastructure/    保存、薄いクエリ、DTO の変換、DI の登録、エンドポイント
  Host/                      各コンテキストの登録とエンドポイントを呼ぶだけ
tests/
  OrderTaking.Tests/         ワークフローのテスト、DI の登録のテスト、依存の向きのテスト
```

依存の向き:

| プロジェクト | 参照してよいもの |
|---|---|
| `SharedKernel` | なし |
| `X.Domain` | `SharedKernel` だけ（フレームワークや I/O にも依存しない） |
| `X.Contracts` | なし |
| `X.Infrastructure` | 自分の `Domain` と `Contracts`、他のコンテキストの `Contracts`、`SharedKernel` |
| `Host` | 各コンテキストの `Infrastructure` |

どのコンテキストも層の役割は同じで、違いは Domain 層の厚さ（ワークフローやポリシーの量）だけです。

| 置くもの | 層 |
|---|---|
| 業務ルール（制約付きの型、状態ごとの型、コマンドとルールのあるクエリのワークフロー、権限・公開範囲のポリシー） | Domain |
| 薄いクエリ（見てよいものを絞り込んで返すだけ。判定はドメインのポリシーで） | Infrastructure |
| DB、外部 API、メール送信などの I/O | Infrastructure |
| 他のコンテキストへの腐敗防止層 | 使う側の Infrastructure |
| DTO とドメイン型の変換 | Infrastructure |
| DI の登録（`AddOrdering()`）、エンドポイント（`MapOrderingEndpoints()`） | Infrastructure |
| 他のコンテキストに公開する型やインターフェース | Contracts |

## 主なファイル

| パス | 内容 | ルール |
|---|---|---|
| `src/SharedKernel/Result.cs` | `union Result<T, E>`、Map/Bind、LINQ クエリ構文用の Select/SelectMany、Traverse | 6, 13 |
| `src/SharedKernel/Validation.cs` | `ValidationError` と、制約付きの型を作るヘルパー | 1, 13 |
| `src/Ordering.Domain/Common/SimpleTypes.cs` | 制約付きの単純型（`String50`、`EmailAddress`、`ProductCode` など） | 1, 2, 3 |
| `src/Ordering.Domain/PlaceOrder/PublicTypes.cs` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/Ordering.Domain/PlaceOrder/InternalTypes.cs` | 途中の状態（`ValidatedOrder`） | 4 |
| `src/Ordering.Domain/PlaceOrder/Workflow.cs` | Validate → Price → Acknowledge → CreateEvents のパイプライン | 5, 7 |
| `src/Ordering.Domain/BannedSymbols.txt` | ドメインで使用禁止の API（現在時刻、乱数、I/O など） | 7 |
| `src/Ordering.Contracts/OrderingEvents.cs` | 他のコンテキストに公開するイベントの DTO | 8, 12 |
| `src/Ordering.Infrastructure/OrderingModule.cs` | 注文コンテキストの入口（`AddOrdering()`、`MapOrderingEndpoints()`） | 7, 14 |
| `src/Ordering.Infrastructure/PlaceOrder/PlaceOrderCompositionRoot.cs` | DI でインフラを解決し、ワークフローの delegate を組み立てて登録 | 7 |
| `src/Ordering.Infrastructure/PlaceOrder/CatalogAdapter.cs` | 腐敗防止層。カタログの `ICatalogQueries` を注文の delegate 型に変換 | 12 |
| `src/Ordering.Infrastructure/PlaceOrder/ExternalServices.cs` | 外部サービスの仮実装（住所確認、メール送信） | 7 |
| `src/Ordering.Infrastructure/PlaceOrder/OrderFormDto.cs`、`EventMapping.cs` | HTTP の入力 DTO と、ドメイン型 → 契約・応答 DTO の変換 | 8 |
| `src/Catalog.Contracts/CatalogQueries.cs` | カタログの公開契約（`ProductSummary`、`ICatalogQueries`） | 12 |
| `src/Catalog.Domain/Common/ProductAccessPolicy.cs` | 誰が何を見てよいか・してよいかのポリシー（純粋関数） | 11 |
| `src/Catalog.Domain/RegisterProduct/` | 製品の登録。権限の確認・重複の確認・イベントがあるのでワークフロー（コマンド） | 11 |
| `src/Catalog.Domain/QuotePrice/` | 見積もり。状態は変えないが、検証・可視性・割引のルールがあるのでワークフロー（クエリ） | 11 |
| `src/Catalog.Infrastructure/ProductQueries.cs` | 製品一覧・詳細。見てよいものを絞り込むだけなので薄いクエリ。ただしポリシーは必ず通す | 11 |
| `src/Catalog.Infrastructure/CatalogModule.cs` | カタログの入口（`AddCatalog()`、`MapCatalogEndpoints()`）。登録したイベントを受けて保存する | 7, 14 |
| `src/Host/Program.cs` | 各コンテキストの登録とエンドポイントを呼ぶだけ | 14 |
| `tests/OrderTaking.Tests/PlaceOrderTests.cs` | ワークフローのテスト（コンテナもモックライブラリも使わない） | — |
| `tests/OrderTaking.Tests/CatalogTests.cs` | カタログのワークフローとポリシーのテスト | 11 |
| `tests/OrderTaking.Tests/CompositionRootTests.cs` | DI の登録が解決できるか、ライフタイムの不整合がないか | 7 |
| `tests/OrderTaking.Tests/ArchitectureTests.cs` | 依存の向きの検査 | 7, 12, 14 |

## 書き方の約束

- **union の switch** では `_` や `default` を使わない。中身が `null`（union の default 値）の場合は `null =>` の腕で受ける。
- **Result の合成** は LINQ のクエリ構文（`from ... in ... select`）で書く。クエリ式の中では `await` できないので、非同期の処理は先に実行して結果を変数に入れておく（`Workflow.ValidateOrder` 参照）。
- **union の組み込みプロパティ `Value`（object）** と名前がぶつかるので、union に足すメンバーは `Code`、`Amount` など別の名前にする。
- **`Result` と `ValidationError` は `SharedKernel` にある。** 最初は注文の `Common` にあったが、カタログにワークフローを作ったときに移した（ルール13）。

## 注意

- 作成時の環境に .NET 11 SDK がなかったため、**コンパイルとテストは未実行**です。最初に `dotnet test` を通してください。
- NuGet パッケージのバージョンは作成時点のものです。必要に応じて更新してください。
