# sstack-csharp

sstack（Scott Wlaschin『Domain Modeling Made Functional』のエッセンスを取り込んだ独自のスキル集）の C# 15（.NET 11、union 型）版です。

## 中身

| 種類 | 名前 | 役割 |
|---|---|---|
| スキル | `sstack-csharp` | C# のドメインコードを書く・直す・レビューするときに自動で読み込まれるルール集。お手本コード（本の注文ワークフロー）、union 型の注意点、チェックリスト、プロジェクト設定を同梱 |
| スキル | `/sstack-cs-design` | 新しいワークフローの流れを文書と Quint の形式仕様（`docs/workflows/`）に書いて検査し、開発者の合意を待って止まる。合意の後は確認せずに、型・実装・テストを最後まで書いて確かめる。例: `/sstack-cs-design 注文をキャンセルする` |
| スキル | `/sstack-cs-review` | 未コミットの変更（または指定したファイル）をレビュー用エージェントでチェックし、修正を手伝う |
| エージェント | `sstack-cs-reviewer` | 読み取り専用のレビュアー。違反をルール番号・ファイルと行・修正案付きで報告する |
| フック | 編集後の簡易チェック | `.cs` ファイルの編集後に grep で違反の疑い（union の switch の `_`、ドメインでの `DateTime.Now`・例外・setter など）を調べてエージェントに伝える |

## 使い方

1. 新しいワークフローは `/sstack-cs-design <説明>` でワークフローの文書と形式仕様（Quint）から設計し、仕様と文書を見て合意する。確認を求められるのはこの1回だけで、合意の後は型・実装・テストが最後まで書かれる。形式仕様の検査には Node.js が要る（`npx @informalsystems/quint@0.35.0`。`skills/sstack-csharp/references/formal-spec.md`）
2. 実装後やコミット前に `/sstack-cs-review` でレビューする
3. 合成ルートは .NET の DI で組み立てる（`skills/sstack-csharp/references/composition-root.md`）。インフラの実装を DI で解決し、ワークフローの delegate に組み立てて登録する
4. コンテキストごとに Contracts / Domain / Infrastructure の3つのプロジェクトをそろえる（`skills/sstack-csharp/references/project-structure.md`）
5. コマンドは原則ワークフロー、クエリもルールがあればワークフローにする（薄いクエリも Domain に置き、ポリシーは必ず通す）。ワークフローは保存まで行い、Infrastructure には依存の実装と変換だけを書く。別のコンテキストのものは腐敗防止層でつなぐ（`skills/sstack-csharp/references/workflow-or-not.md`、`cross-context.md`）
6. 1つのリクエストで複数のコンテキストを更新するときは、イベントとアウトボックスで伝える（`skills/sstack-csharp/references/cross-context-updates.md`）
7. ルールをビルドでも強制したい場合は、`skills/sstack-csharp/references/project-setup.md` の設定（警告をエラーに、禁止 API、アーキテクチャテスト）をプロジェクトに入れる

## フックの設定

- ドメイン層の判定は、ファイルパスに `Domain` / `domain` を含むかどうかで行います。変えたい場合は環境変数 `SSTACK_DOMAIN_PATH_PATTERN` に正規表現を設定します
- テストプロジェクト（パスに `Tests` / `test` を含むもの）は対象外です
- 特定の行を対象外にするには、行末に `// sstack-ignore: 理由` と書きます
- `Common` のファイルが 300 行を超えると分割を提案します。目安は `SSTACK_COMMON_MAX_LINES` で変えられます
- 一時的に止めるには `SSTACK_HOOK_DISABLED=1` を設定します
- 旧名（dmmf-skills）のときの `DMMF_*` の環境変数と `// dmmf-ignore: 理由` も、そのまま使えます
- bash が必要です（Windows では Git Bash や WSL）

## 注意

- 同梱のお手本コードは、`dotnet test` と Host のビルドが .NET 11 SDK（Docker の `mcr.microsoft.com/dotnet/sdk:11.0`）で通ることを確認しています
- フックは grep による簡易チェックなので、誤検出や見逃しがあります。正確な検出には Roslyn アナライザーが必要です
