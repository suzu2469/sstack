# dmmf-fsharp

Scott Wlaschin『Domain Modeling Made Functional』の流儀を、F# でコーディングエージェントに守らせるためのプラグインです。

## 中身

| 種類 | 名前 | 役割 |
|---|---|---|
| スキル | `dmmf-fsharp` | F# のドメインコードを書く・直す・レビューするときに自動で読み込まれるルール集。お手本コード（本の注文ワークフロー）、F# のつまずきやすい点、チェックリスト、プロジェクト設定を同梱 |
| スキル | `/dmmf-fs-design` | 新しいワークフローの流れを文書と Quint の形式仕様（`docs/workflows/`）に書いて検査し、開発者の合意を待って止まる。合意の後は確認せずに、型・実装・テストを最後まで書いて確かめる。例: `/dmmf-fs-design 注文をキャンセルする` |
| スキル | `/dmmf-fs-review` | 未コミットの変更（または指定したファイル）をレビュー用エージェントでチェックし、修正を手伝う |
| エージェント | `dmmf-fs-reviewer` | 読み取り専用のレビュアー。違反をルール番号・ファイルと行・修正案付きで報告する |
| フック | 編集後の簡易チェック | `.fs` ファイルの編集後に grep で違反の疑い（判別共用体の match の `\| _ ->`、ドメインでの `DateTime.Now`・`printfn`・`failwith`・`mutable` など）を調べてエージェントに伝える |

## 使い方

1. 新しいワークフローは `/dmmf-fs-design <説明>` でワークフローの文書と形式仕様（Quint）から設計し、仕様と文書を見て合意する。確認を求められるのはこの1回だけで、合意の後は型・実装・テストが最後まで書かれる。形式仕様の検査には Node.js が要る（`npx @informalsystems/quint@0.35.0`。`skills/dmmf-fsharp/references/formal-spec.md`）
2. 実装後やコミット前に `/dmmf-fs-review` でレビューする
3. コンテキストごとに Contracts / Domain / Infrastructure の3つのプロジェクトをそろえる（`skills/dmmf-fsharp/references/project-structure.md`）
4. コマンドは原則ワークフロー、クエリもルールがあればワークフローにする（薄いクエリも Domain に置き、ポリシーは必ず通す）。ワークフローは保存まで行い、Infrastructure には依存の実装と変換だけを書く。別のコンテキストのものは腐敗防止層でつなぐ（`skills/dmmf-fsharp/references/workflow-or-not.md`、`cross-context.md`）
5. 1つのリクエストで複数のコンテキストを更新するときは、イベントとアウトボックスで伝える（`skills/dmmf-fsharp/references/cross-context-updates.md`）
6. ルールをビルドでも強制したい場合は、`skills/dmmf-fsharp/references/project-setup.md` の設定（網羅漏れをエラーに、アーキテクチャテスト）をプロジェクトに入れる

Result の合成には FsToolkit.ErrorHandling（`result { }` / `asyncResult { }`）を使う前提です。

## フックの設定

- ドメイン層の判定は、ファイルパスに `Domain` / `domain` を含むかどうかで行います。変えたい場合は環境変数 `DMMF_DOMAIN_PATH_PATTERN` に正規表現を設定します
- テストプロジェクト（パスに `Tests` / `test` を含むもの）は対象外です
- 特定の行を対象外にするには、行末に `// dmmf-ignore: 理由` と書きます
- `Common` のファイルが 300 行を超えると分割を提案します。目安は `DMMF_COMMON_MAX_LINES` で変えられます
- 一時的に止めるには `DMMF_HOOK_DISABLED=1` を設定します
- bash が必要です（Windows では Git Bash や WSL）

## 注意

- 同梱のお手本コードは、`dotnet test` と Host のビルドが .NET 11 SDK（Docker の `mcr.microsoft.com/dotnet/sdk:11.0`）で通ることを確認しています
- フックは grep による簡易チェックなので、誤検出や見逃しがあります
