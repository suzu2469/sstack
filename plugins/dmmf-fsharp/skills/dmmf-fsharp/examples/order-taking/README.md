# OrderTaking（F#）— 『Domain Modeling Made Functional』の注文ワークフローのお手本

本の第2部・第3部にある「注文を受け付ける（PlaceOrder）」ワークフローを、本の流儀のまま F# で書いたものです。
注文（ワークフローで作るコアドメイン）と、カタログ（読み取りと単純な CRUD だけの補助的な領域）の2つのコンテキストがあり、注文はカタログを腐敗防止層経由で使います。
Result の合成には FsToolkit.ErrorHandling の `result { }` / `asyncResult { }` を使っています。
コーディングエージェントには「新しいワークフローはこのリポジトリに倣って書くこと」と指示して使います。

```sh
dotnet test tests/OrderTaking.Tests
dotnet run --project src/OrderTaking.Api
```

## 構成

| パス | 内容 | 対応するルール |
|---|---|---|
| `src/OrderTaking.Domain/Common/SimpleTypes.fs` | 制約付きの単純型（private な単一ケース共用体 + create/value） | 1, 2, 3 |
| `src/OrderTaking.Domain/Common/CompoundTypes.fs` | 複合型（`CustomerInfo`、`Address`） | 1 |
| `src/OrderTaking.Domain/PlaceOrder/PublicTypes.fs` | ワークフローの入力・出力イベント・エラー・依存の型 | 2, 5, 7 |
| `src/OrderTaking.Domain/PlaceOrder/InternalTypes.fs` | 途中の状態（`ValidatedOrder`）と各ステップの関数の型 | 4, 5 |
| `src/OrderTaking.Domain/PlaceOrder/Implementation.fs` | Validate → Price → Acknowledge → CreateEvents の実装 | 5, 6, 7 |
| `src/OrderTaking.Catalog/` | カタログ コンテキスト。業務ルールがほぼないので、ワークフローにせず読み取り（`ProductQueries`）と単純な CRUD（`ProductCommands`）だけで作る | 11 |
| `src/OrderTaking.Api/CatalogAdapter.fs` | 腐敗防止層。カタログの公開 API を注文の関数の型（`CheckProductCodeExists`、`GetProductPrice`）に変換する | 12 |
| `src/OrderTaking.Api/Dto.fs` | DTO とドメイン型の変換 | 8 |
| `src/OrderTaking.Api/Program.fs` | 合成ルート（依存の部分適用）とエンドポイント | 7 |
| `tests/OrderTaking.Tests/PlaceOrderTests.fs` | ワークフローのテスト（モックライブラリなし） | — |
| `tests/OrderTaking.Tests/ArchitectureTests.fs` | ドメインが Web/DB/IO に依存していないか、注文とカタログが互いに依存していないかの検査 | 7, 12 |

## 書き方の約束

- 判別共用体の `match` では `| _ ->` を使わず、ケースを列挙する。ケースを追加したときにコンパイラ（FS0025）が漏れを教えてくれるようにするため。
- 同じフィールド名のレコードが複数あるので、レコードを作るときは `{ 型名.最初のフィールド = ... }` と型名で修飾するか、`let x: 型 = { ... }` と型注釈を付ける。
- ファイルの順番がコンパイル順。型のファイル → 実装のファイルの順に並べる。

## 注意

- 作成時の環境に .NET SDK がなかったため、**コンパイルとテストは未実行**です。最初に `dotnet test` を通してください。
- NuGet パッケージのバージョンは作成時点のものです。必要に応じて更新してください。
