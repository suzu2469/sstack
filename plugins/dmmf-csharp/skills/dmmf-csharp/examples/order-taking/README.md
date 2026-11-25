# OrderTaking — 『Domain Modeling Made Functional』の注文ワークフローを C# 15 で書いたお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、C# 15 の `union` 型で書き直したものです。
注文（ワークフローで作るコアドメイン）と、カタログ（読み取りと単純な CRUD だけの補助的な領域）の2つのコンテキストがあり、注文はカタログを腐敗防止層経由で使います。
コーディングエージェントには「新しいワークフローはこのリポジトリに倣って書くこと」と指示して使います。

## 必要なもの

- .NET 11 SDK（C# 15）

```sh
dotnet test tests/OrderTaking.Tests
dotnet run --project src/OrderTaking.Api
```

## 構成

| パス | 内容 | 対応するルール |
|---|---|---|
| `src/OrderTaking.Domain/Common/Result.cs` | `union Result<T, E>`、Map/Bind、LINQ クエリ構文用の Select/SelectMany、Traverse | 6 |
| `src/OrderTaking.Domain/Common/SimpleTypes.cs` | 制約付きの単純型（`String50`、`EmailAddress`、`ProductCode` など） | 1, 2, 3 |
| `src/OrderTaking.Domain/Common/CompoundTypes.cs` | 複合型（`CustomerInfo`、`Address`） | 1 |
| `src/OrderTaking.Domain/PlaceOrder/PublicTypes.cs` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/OrderTaking.Domain/PlaceOrder/InternalTypes.cs` | 途中の状態（`ValidatedOrder`） | 4 |
| `src/OrderTaking.Domain/PlaceOrder/Workflow.cs` | Validate → Price → Acknowledge → CreateEvents のパイプライン | 5, 7 |
| `src/OrderTaking.Domain/BannedSymbols.txt` | ドメインで使用禁止の API（現在時刻、乱数、I/O など） | 7 |
| `src/OrderTaking.Api/PlaceOrder/Dtos.cs` | DTO とドメイン型の変換 | 8 |
| `src/OrderTaking.Catalog/` | カタログ コンテキスト。業務ルールがほぼないので、ワークフローにせず読み取り（`ProductQueries`）と単純な CRUD（`ProductCommands`）だけで作る | 11 |
| `src/OrderTaking.Api/PlaceOrder/CatalogAdapter.cs` | 腐敗防止層。カタログの公開 API を注文の delegate 型（`CheckProductCodeExists`、`GetProductPrice`）に変換する | 12 |
| `src/OrderTaking.Api/Catalog/CatalogEndpoints.cs` | カタログの登録とエンドポイント（ワークフローなしで直接呼ぶ） | 11 |
| `src/OrderTaking.Api/PlaceOrder/Infrastructure.cs` | インフラの実装（DI に登録するクラス。仮実装） | 7 |
| `src/OrderTaking.Api/PlaceOrder/PlaceOrderCompositionRoot.cs` | 合成ルート：DI でインフラを解決し、ワークフローの delegate を組み立てて登録 | 7 |
| `src/OrderTaking.Api/Program.cs` | 登録の呼び出しとエンドポイント | 7 |
| `tests/OrderTaking.Tests/PlaceOrderTests.cs` | ワークフローのテスト（モックライブラリなし） | — |
| `tests/OrderTaking.Tests/ArchitectureTests.cs` | ドメインが Web/DB/IO/DI に依存していないか、注文とカタログが互いに依存していないかの検査 | 7, 12 |
| `tests/OrderTaking.Tests/CompositionRootTests.cs` | DI の登録が解決できるか、ライフタイムの不整合がないかの検査 | 7 |

## 書き方の約束

- **union の switch** では `_` や `default` を使わない。中身が `null`（union の default 値）の場合は `null =>` の腕で受ける。
  `_` を書くと、ケースを追加したときにコンパイラが漏れを教えてくれなくなるため。
- **Result の合成** は LINQ のクエリ構文（`from ... in ... select`）で書く。F# のコンピュテーション式の代わり。
  クエリ式の中では `await` できないので、非同期の処理は先に実行して結果を変数に入れておく（`Workflow.ValidateOrder` 参照）。
- **union の組み込みプロパティ `Value`（object）** と名前がぶつかるので、union に足すメンバーは `Code`、`Amount` など別の名前にする。

## 注意

- 作成時の環境に .NET 11 SDK がなかったため、**コンパイルとテストは未実行**です。最初に `dotnet test` を通してください。
- NuGet パッケージのバージョンは作成時点のものです。必要に応じて更新してください。
