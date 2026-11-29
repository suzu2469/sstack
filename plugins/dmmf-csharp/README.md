# dmmf-csharp

Scott Wlaschin『Domain Modeling Made Functional』の流儀を、C# 15（.NET 11）の union 型を使ってコーディングエージェントに守らせるためのプラグインです。

## 中身

| 種類 | 名前 | 役割 |
|---|---|---|
| スキル | `dmmf-csharp` | C# のドメインコードを書く・直す・レビューするときに自動で読み込まれるルール集。お手本コード（本の注文ワークフロー）、union 型の注意点、チェックリスト、プロジェクト設定を同梱 |
| スキル | `/dmmf-design` | 新しいワークフローの流れを文書（`docs/workflows/`）に書き、確認待ちで止まる。承認後に型と実装をまとめて書いて確かめる。例: `/dmmf-design 注文をキャンセルする` |
| スキル | `/dmmf-review` | 未コミットの変更（または指定したファイル）をレビュー用エージェントでチェックし、修正を手伝う |
| エージェント | `dmmf-reviewer` | 読み取り専用のレビュアー。違反をルール番号・ファイルと行・修正案付きで報告する |
| フック | 編集後の簡易チェック | `.cs` ファイルの編集後に grep で違反の疑い（union の switch の `_`、ドメインでの `DateTime.Now`・例外・setter など）を調べてエージェントに伝える |

## 使い方

1. 新しいワークフローは `/dmmf-design <説明>` でワークフローの文書から設計し、文書を確認して承認する（承認後、型と実装はまとめて書かれる）
2. 実装後やコミット前に `/dmmf-review` でレビューする
3. 合成ルートは .NET の DI で組み立てる（`skills/dmmf-csharp/references/composition-root.md`）。インフラの実装を DI で解決し、ワークフローの delegate に組み立てて登録する
4. コンテキストごとに Contracts / Domain / Infrastructure の3つのプロジェクトをそろえる（`skills/dmmf-csharp/references/project-structure.md`）
5. コマンドは原則ワークフロー、クエリもルールがあればワークフローにする（薄いクエリも Domain に置き、ポリシーは必ず通す）。ワークフローは保存まで行い、Infrastructure には依存の実装と変換だけを書く。別のコンテキストのものは腐敗防止層でつなぐ（`skills/dmmf-csharp/references/workflow-or-not.md`、`cross-context.md`）
6. 1つのリクエストで複数のコンテキストを更新するときは、イベントとアウトボックスで伝える（`skills/dmmf-csharp/references/cross-context-updates.md`）
7. ルールをビルドでも強制したい場合は、`skills/dmmf-csharp/references/project-setup.md` の設定（警告をエラーに、禁止 API、アーキテクチャテスト）をプロジェクトに入れる

## フックの設定

- ドメイン層の判定は、ファイルパスに `Domain` / `domain` を含むかどうかで行います。変えたい場合は環境変数 `DMMF_DOMAIN_PATH_PATTERN` に正規表現を設定します
- テストプロジェクト（パスに `Tests` / `test` を含むもの）は対象外です
- 特定の行を対象外にするには、行末に `// dmmf-ignore: 理由` と書きます
- `Common` のファイルが 300 行を超えると分割を提案します。目安は `DMMF_COMMON_MAX_LINES` で変えられます
- 一時的に止めるには `DMMF_HOOK_DISABLED=1` を設定します
- bash が必要です（Windows では Git Bash や WSL）

## 注意

- 同梱のお手本コードは、作成時の環境に .NET 11 SDK がなかったためコンパイル未確認です。最初に `dotnet test` を通してください
- フックは grep による簡易チェックなので、誤検出や見逃しがあります。正確な検出には Roslyn アナライザーが必要です
