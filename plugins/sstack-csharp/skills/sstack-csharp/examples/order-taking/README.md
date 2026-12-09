# OrderTaking — 『Domain Modeling Made Functional』の注文ワークフローを C# 15 で書いたお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、C# 15 の `union` 型で書き直したものです。
注文・カタログ・在庫の3つのコンテキストがあり、どれも同じ3層構成にしています。
注文は本のワークフロー、カタログは「製品の登録（コマンドのワークフロー）」「見積もり（クエリのワークフロー）」「製品一覧（ポリシーを通す薄いクエリ）」の3種類を示しています（ルール11）。
注文を受け付けると在庫コンテキストが在庫を引き当て、その結果で注文が確定か取り消しに進みます。コンテキストをまたぐ更新は、アウトボックスとイベントで結果整合させています（ルール15）。
どのワークフローも「読み込み → 判断 → 保存」までを自分で行い、I/O は依存の delegate を通します。Infrastructure には、依存の実装・変換・トランザクションなどの技術的な処理・DI の登録だけを書いています（ルール7）。
コーディングエージェントには「新しいコードはこのリポジトリに倣って書くこと」と指示して使います。
読むときは、まずワークフローの文書と形式仕様（`docs/workflows/README.md` から辿る `.md` と `.qnt`）で流れ・イベントのつながり・守る性質を掴み、それからコードを読みます。

## 必要なもの

- .NET 11 SDK（C# 15）

```sh
dotnet test tests/OrderTaking.Tests
dotnet run --project src/Host
```

## プロジェクト構成（ルール14）

```
src/
  Messaging/                 アウトボックスと配信の技術的な部品（業務の概念は置かない）
  SharedKernel/              複数のコンテキストで意味が完全に同じ小さな型（Result、ValidationError、ConstrainedType）
  Ordering.Contracts/        注文が外に公開する契約（イベントの DTO）
  Ordering.Domain/           注文の型とワークフロー（アプリケーションの振る舞いはここだけ。I/O は依存の delegate を通す）
  Ordering.Infrastructure/   依存の実装（保存・外部サービス）、カタログへの腐敗防止層、DTO の変換、DI の登録、エンドポイント
  Catalog.Contracts/         カタログが外に公開する契約（ProductSummary、ICatalogQueries、ProductRegisteredDto）
  Catalog.Domain/            カタログの型、ワークフロー（RegisterProduct、QuotePrice）、薄いクエリ（Queries）、権限・公開範囲のポリシー
  Catalog.Infrastructure/    保存・読み込みの実装、DTO の変換、DI の登録、エンドポイント
  Inventory.Contracts/       在庫が外に公開するイベント（StockReservedDto、StockReservationFailedDto）
  Inventory.Domain/          在庫の型とワークフロー（ReserveStock）
  Inventory.Infrastructure/  保存・読み込みの実装、注文のイベントの受け取り（腐敗防止層）、DI の登録
  Host/                      各コンテキストの登録とエンドポイントを呼ぶだけ
tests/
  OrderTaking.Tests/         ワークフローのテスト、DI の登録のテスト、依存の向きのテスト
```

依存の向き:

| プロジェクト | 参照してよいもの |
|---|---|
| `SharedKernel` | なし |
| `Messaging` | なし（技術的な部品） |
| `X.Domain` | `SharedKernel` だけ（フレームワークや I/O にも依存しない） |
| `X.Contracts` | なし |
| `X.Infrastructure` | 自分の `Domain` と `Contracts`、他のコンテキストの `Contracts`、`SharedKernel`、`Messaging` |
| `Host` | 各コンテキストの `Infrastructure` と `Messaging` |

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
| `src/SharedKernel/NonEmptyList.cs` | 1つ以上の要素を持つリスト（明細は1つ以上、を型で表す） | 3, 13 |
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
| `src/Ordering.Infrastructure/PlaceOrder/ExternalServices.cs` | 外部サービスの仮実装（住所確認） | 7 |
| `src/Ordering.Infrastructure/PlaceOrder/OrderFormDto.cs`、`EventMapping.cs` | HTTP の入力 DTO と、ドメイン型 → 契約・応答 DTO の変換 | 8 |
| `src/Catalog.Contracts/CatalogQueries.cs` | カタログの公開契約（`ProductSummary`、`ICatalogQueries`） | 12 |
| `src/Catalog.Domain/Common/ProductAccessPolicy.cs` | 誰が何を見てよいか・してよいかのポリシー（純粋関数） | 11 |
| `src/Catalog.Domain/RegisterProduct/` | 製品の登録。権限の確認・重複の確認・イベントがあるのでワークフロー（コマンド）。保存は「製品コードがまだ登録されていないときだけ追加する」で、登録済みの製品を上書きしない | 11 |
| `src/Catalog.Domain/QuotePrice/` | 見積もり。状態は変えないが、検証・見積もれる製品（公開中だけ。誰が頼んでも同じ）の判定・割引（0.01 未満は切り捨て）のルールがあるのでワークフロー（クエリ） | 11 |
| `src/Catalog.Domain/Queries/ProductQueries.cs` | 製品一覧・詳細。見てよいものを絞り込むだけなので薄いクエリ（読み込みを受け取る小さな関数）。ポリシーは必ず通す | 11 |
| `src/Catalog.Infrastructure/ProductStorage.cs`、`ProductStore.cs` | ワークフローと薄いクエリの保存・読み込みの依存の実装。製品の追加は、確認と追加を1回の操作で行う（本番では製品コードの一意制約） | 7 |
| `src/Catalog.Infrastructure/CatalogQueries.cs` | 他のコンテキストに公開する問い合わせ（契約の形との変換だけ） | 12 |
| `src/Catalog.Infrastructure/CatalogModule.cs` | カタログの入口（`AddCatalog()`、`MapCatalogEndpoints()`） | 7, 14 |
| `src/Ordering.Domain/Common/OrderLifecycle.cs` | 注文の状態（引き当て待ち → 確定 / 取り消し）と価格計算済みの注文 | 4, 15 |
| `src/Ordering.Domain/ApplyStockReservation/` | 在庫の引き当て結果を注文に反映するワークフロー | 15 |
| `src/Ordering.Domain/AcknowledgeOrder/` | 確認メールを送るワークフロー。注文の保存とは別のワークフローにし、OrderPlaced を受けて動く。送ったかどうかの記録で2回目を防ぐ | 7, 15 |
| `src/Ordering.Infrastructure/AcknowledgeOrder/` | 自分の OrderPlaced の受け取り（外部への副作用を含むので ReceiveOnceAsync で包まない。送信サービスが受け付けなかったら「あとで送り直す」と答える）、メール送信の実装（送信サービスのクライアント `IMailServiceClient` の答えをワークフローの言葉に変換する）、登録 | 7, 15 |
| `src/Ordering.Infrastructure/OrderStore.cs` | ワークフローの保存・読み込みの依存の実装（注文の保存とイベントのアウトボックスへの記録を1つのトランザクションで） | 7, 15 |
| `src/Ordering.Infrastructure/OrderingSession.cs` | リクエスト・メッセージごとの読み書き（本番では Scoped の `DbContext`）。`SaveChangesAsync` でまとめて反映 | 15 |
| `src/Ordering.Infrastructure/ApplyStockReservation/` | 在庫のイベントの受け取り（変換・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/Ordering.Infrastructure/OrderingDatabase.cs` | 注文の DB の代わり（注文・アウトボックス・処理済みメッセージ） | 15 |
| `src/Inventory.Domain/ReserveStock/` | 在庫を引き当てるワークフロー（全部引き当てるか、まったく引き当てないか） | 15 |
| `src/Inventory.Infrastructure/StockStore.cs` | 在庫の読み込み・保存の依存の実装 | 7 |
| `src/Inventory.Infrastructure/OrderPlacedHandler.cs` | 注文の OrderPlaced の受け取り（変換・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/Messaging/` | アウトボックス、配信（`OutboxRelay`。ハンドラーがすべて処理し終え、どれも「あとで送り直す」（`RetryLater`）と答えなかったメッセージだけを配信済みにする）、ハンドラーの基底クラス、重複の除外（`Inbox.ReceiveOnceAsync`） | 15 |
| `src/Host/Program.cs` | 各コンテキストの登録とエンドポイントを呼ぶだけ | 14 |
| `tests/OrderTaking.Tests/PlaceOrderTests.cs` | ワークフローのテスト（コンテナもモックライブラリも使わない） | — |
| `tests/OrderTaking.Tests/AcknowledgeOrderTests.cs` | 確認メールのワークフローのテスト（送る、すでに送ってあれば送らない、送れなかったら記録せず、送り直したら送って記録する） | 7 |
| `tests/OrderTaking.Tests/CatalogTests.cs` | カタログのワークフローとポリシーのテスト | 11 |
| `tests/OrderTaking.Tests/StockReservationTests.cs` | 在庫の引き当てと、その結果の反映のワークフローのテスト | 15 |
| `tests/OrderTaking.Tests/CrossContextFlowTests.cs` | 注文 → 在庫 → 注文の流れ（アウトボックスの配信、冪等、確認メールの送り直し）のテスト | 15 |
| `tests/OrderTaking.Tests/OutboxRelayTests.cs` | 配信の決まり（「あとで送り直す」メッセージは配信済みにしない、後ろのメッセージは止めない、なくなるまで繰り返す配信が止まる）のテスト | 15 |
| `tests/OrderTaking.Tests/CompositionRootTests.cs` | DI の登録が解決できるか、ライフタイムの不整合がないか | 7 |
| `tests/OrderTaking.Tests/ArchitectureTests.cs` | 依存の向きの検査 | 7, 12, 14 |

## 書き方の約束

- **union の switch** では `_` や `default` を使わない。中身が `null`（union の default 値）の場合は `null =>` の腕で受ける。
- **Result の合成** は LINQ のクエリ構文（`from ... in ... select`）で書く。クエリ式の中では `await` できないので、非同期の処理は先に実行して結果を変数に入れておく（`Workflow.ValidateOrder` 参照）。
- **union の組み込みプロパティ `Value`（object）** と名前がぶつかるので、union に足すメンバーは `Code`、`Amount` など別の名前にする。
- **`Result` と `ValidationError` は `SharedKernel` にある。** 最初は注文の `Common` にあったが、カタログにワークフローを作ったときに移した（ルール13）。

## 注意

- `dotnet test tests/OrderTaking.Tests` と `dotnet build src/Host` が .NET 11 SDK（Docker の `mcr.microsoft.com/dotnet/sdk:11.0`）で通ることを確認しています。
- NuGet パッケージのバージョンは作成時点のものです。必要に応じて更新してください。
