# OrderTaking（F#）— 『Domain Modeling Made Functional』の注文ワークフローのお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、本の流儀のまま F# で書いたものです。
注文・カタログ・在庫の3つのコンテキストがあり、どれも同じ3層構成にしています。
注文は本のワークフロー、カタログは「製品の登録（コマンドのワークフロー）」「見積もり（クエリのワークフロー）」「製品一覧（ポリシーを通す薄いクエリ）」の3種類を示しています（ルール11）。
注文を受け付けると在庫コンテキストが在庫を引き当て、その結果で注文が確定か取り消しに進みます。コンテキストをまたぐ更新は、アウトボックスとイベントで結果整合させています（ルール15）。
どのワークフローも「読み込み → 判断 → 保存」までを自分で行い、I/O は依存の関数を通します。Infrastructure には、依存の実装・変換・トランザクションなどの技術的な処理・組み立てだけを書いています（ルール7）。
Result の合成には FsToolkit.ErrorHandling の `result { }` / `asyncResult { }` を使っています。
コーディングエージェントには「新しいコードはこのリポジトリに倣って書くこと」と指示して使います。
読むときは、まずワークフローの文書と形式仕様（`docs/workflows/README.md` から辿る `.md` と `.qnt`）で流れ・イベントのつながり・守る性質を掴み、それからコードを読みます。

```sh
dotnet test tests/OrderTaking.Tests
dotnet run --project src/Host
```

## プロジェクト構成（ルール14）

```
src/
  Messaging/                 アウトボックスと配信の技術的な部品（業務の概念は置かない）
  SharedKernel/              複数のコンテキストで意味が完全に同じ小さな型（ValidationError、ConstrainedType、NonEmptyList）
  Ordering.Contracts/        注文が外に公開する契約（イベントの DTO）
  Ordering.Domain/           注文の型とワークフロー（アプリケーションの振る舞いはここだけ。I/O は依存の関数を通す）
  Ordering.Infrastructure/   依存の実装（保存・外部サービス）、カタログへの腐敗防止層、DTO の変換、組み立て、エンドポイント
  Catalog.Contracts/         カタログが外に公開する契約（ProductSummary、CatalogQueries、ProductRegisteredDto）
  Catalog.Domain/            カタログの型、ワークフロー（RegisterProduct、QuotePrice）、薄いクエリ（ProductQueries）、権限・公開範囲のポリシー
  Catalog.Infrastructure/    保存・読み込みの実装、DTO の変換、組み立て、エンドポイント
  Inventory.Contracts/       在庫が外に公開するイベント（StockReservedDto、StockReservationFailedDto）
  Inventory.Domain/          在庫の型とワークフロー（ReserveStock）
  Inventory.Infrastructure/  保存・読み込みの実装、注文のイベントの受け取り（腐敗防止層）、組み立て
  Host/                      各コンテキストを組み立ててエンドポイントを登録するだけ
tests/
  OrderTaking.Tests/         ワークフローのテスト、依存の向きのテスト
```

依存の向き:

| プロジェクト | 参照してよいもの |
|---|---|
| `SharedKernel` | なし |
| `Messaging` | なし（技術的な部品） |
| `X.Domain` | `SharedKernel` だけ（フレームワークや I/O にも依存しない。FsToolkit.ErrorHandling などの純粋なライブラリは可） |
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
| 組み立て（`OrderingModule.compose`）、エンドポイント（`OrderingModule.mapEndpoints`） | Infrastructure |
| 他のコンテキストに公開する型や関数のレコード | Contracts |

## 主なファイル

| パス | 内容 | ルール |
|---|---|---|
| `src/Ordering.Domain/Common/SimpleTypes.fs` | 制約付きの単純型（private な単一ケース共用体 + create/value） | 1, 2, 3 |
| `src/Ordering.Domain/Common/CompoundTypes.fs` | 複合型（`CustomerInfo`、`Address`） | 1 |
| `src/Ordering.Domain/PlaceOrder/PublicTypes.fs` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/Ordering.Domain/PlaceOrder/InternalTypes.fs` | 途中の状態（`ValidatedOrder`）と各ステップの関数の型 | 4, 5 |
| `src/Ordering.Domain/PlaceOrder/Implementation.fs` | Validate → Price → Acknowledge → CreateEvents の実装 | 5, 6, 7 |
| `src/Ordering.Contracts/OrderingEvents.fs` | 他のコンテキストに公開するイベントの DTO | 8, 12 |
| `src/Ordering.Infrastructure/OrderingModule.fs` | 注文コンテキストの入口（`compose`、`mapEndpoints`） | 7, 14 |
| `src/Ordering.Infrastructure/CatalogAdapter.fs` | 腐敗防止層。カタログの `CatalogQueries` を注文の関数の型に変換 | 12 |
| `src/Ordering.Infrastructure/ExternalServices.fs` | 外部サービスの仮実装（住所確認、メール送信） | 7 |
| `src/Ordering.Infrastructure/OrderFormDto.fs`、`EventMapping.fs` | HTTP の入力 DTO と、ドメイン型 → 契約・応答 DTO の変換 | 8 |
| `src/Catalog.Contracts/CatalogQueries.fs` | カタログの公開契約（`ProductSummary`、`CatalogQueries`） | 12 |
| `src/SharedKernel/Validation.fs` | `ValidationError` と、制約付きの型を作るヘルパー | 1, 13 |
| `src/SharedKernel/NonEmptyList.fs` | 1つ以上の要素を持つリスト（明細は1つ以上、を型で表す。注文・引き当て・見積もりの明細で使う） | 3, 13 |
| `src/Catalog.Domain/Common/ProductAccessPolicy.fs` | 誰が何を見てよいか・してよいかのポリシー（純粋関数） | 11 |
| `src/Catalog.Domain/RegisterProduct/` | 製品の登録。権限の確認・重複の確認・イベントがあるのでワークフロー（コマンド） | 11 |
| `src/Catalog.Domain/QuotePrice/` | 見積もり。状態は変えないが、検証・可視性・割引のルールがあるのでワークフロー（クエリ） | 11 |
| `src/Catalog.Domain/ProductQueries.fs` | 製品一覧・詳細。見てよいものを絞り込むだけなので薄いクエリ（読み込みを受け取る小さな関数）。ポリシーは必ず通す | 11 |
| `src/Catalog.Infrastructure/ProductStorage.fs` | ワークフローと薄いクエリの保存・読み込みの依存の実装 | 7 |
| `src/Catalog.Infrastructure/CatalogContract.fs` | 他のコンテキストに公開する問い合わせ（契約の形との変換だけ） | 12 |
| `src/Catalog.Infrastructure/CatalogModule.fs` | カタログの入口（`compose`、`mapEndpoints`） | 7, 14 |
| `src/Ordering.Domain/Common/OrderLifecycle.fs` | 注文の状態（引き当て待ち → 確定 / 取り消し）と価格計算済みの注文 | 4, 15 |
| `src/Ordering.Domain/ApplyStockReservation/` | 在庫の引き当て結果を注文に反映するワークフロー | 15 |
| `src/Ordering.Infrastructure/OrderingDatabase.fs` | 注文の DB の代わり（`Transaction` の中の書き込みを、すべて反映するか何も反映しないか） | 15 |
| `src/Ordering.Domain/AcknowledgeOrder/` | 確認メールを送るワークフロー。注文の保存とは別のワークフローにし、OrderPlaced を受けて動く。送ったかどうかの記録で2回目を防ぐ | 7, 15 |
| `src/Ordering.Infrastructure/AcknowledgmentHandler.fs` | 自分の OrderPlaced の受け取り（外部への副作用を含むのでトランザクションで包まない。送信サービスが受け付けなければ「あとで送り直す」と答える） | 7, 15 |
| `src/Ordering.Infrastructure/OrderStorage.fs` | ワークフローの保存・読み込みの依存の実装（注文の保存とイベントのアウトボックスへの記録を1つのトランザクションで） | 7, 15 |
| `src/Ordering.Infrastructure/StockReservationHandlers.fs`、`InventoryAdapter.fs` | 在庫のイベントの受け取り（変換・トランザクション・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/Inventory.Domain/ReserveStock/` | 在庫を引き当てるワークフロー（全部引き当てるか、まったく引き当てないか） | 15 |
| `src/Inventory.Infrastructure/StockStorage.fs` | 在庫の読み込み・保存の依存の実装 | 7 |
| `src/Inventory.Infrastructure/OrderPlacedHandler.fs` | 注文の OrderPlaced の受け取り（変換・トランザクション・重複の除外・ワークフローの呼び出しだけ）と腐敗防止層 | 12, 15 |
| `src/Messaging/` | アウトボックス、配信（`OutboxRelay`。受け取るハンドラーがすべて処理し終えたメッセージだけを配信済みにし、`HandlerOutcome.RetryLater` と答えたメッセージは次の配信でもう一度届ける）、ハンドラー、重複の除外（`Inbox.receiveOnce`） | 15 |
| `src/Host/Program.fs` | 各コンテキストを組み立ててエンドポイントを登録するだけ | 14 |
| `tests/OrderTaking.Tests/PlaceOrderTests.fs` | ワークフローのテスト（モックライブラリなし） | — |
| `tests/OrderTaking.Tests/CatalogTests.fs` | カタログのワークフローとポリシーのテスト | 11 |
| `tests/OrderTaking.Tests/StockReservationTests.fs` | 在庫の引き当てと、その結果の反映のワークフローのテスト | 15 |
| `tests/OrderTaking.Tests/AcknowledgeOrderTests.fs` | 確認メールのワークフローのテスト（送る、すでに送ってあれば送らない、送れなかったら記録しない） | 7 |
| `tests/OrderTaking.Tests/CrossContextFlowTests.fs` | 注文 → 在庫 → 注文の流れ（アウトボックスの配信、冪等、受け付けられなかった確認メールの送り直し）のテスト | 15 |
| `tests/OrderTaking.Tests/ArchitectureTests.fs` | 依存の向きの検査 | 7, 12, 14 |

## 書き方の約束

- 判別共用体の `match` では `| _ ->` を使わず、ケースを列挙する。ケースを追加したときにコンパイラ（FS0025）が漏れを教えてくれるようにするため。
- 同じフィールド名のレコードが複数あるので、レコードを作るときは `{ 型名.最初のフィールド = ... }` と型名で修飾するか、`let x: 型 = { ... }` と型注釈を付ける。
- ファイルの順番がコンパイル順。型のファイル → 実装のファイルの順に並べる。
- `event` は F# の予約語なので、変数名に使わない。

## 注意

- `dotnet test tests/OrderTaking.Tests` と `dotnet build src/Host` が .NET 11 SDK（Docker の `mcr.microsoft.com/dotnet/sdk:11.0`）で通ることを確認しています。
- NuGet パッケージのバージョンは作成時点のものです。必要に応じて更新してください。
