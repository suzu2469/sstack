# dmmf-typescript

Scott Wlaschin『Domain Modeling Made Functional』の流儀を、TypeScript でコーディングエージェントに守らせるためのプラグインです。

## 中身

| 種類 | 名前 | 役割 |
|---|---|---|
| スキル | `dmmf-typescript` | TypeScript のドメインコードを書く・直す・レビューするときに自動で読み込まれるルール集。お手本コード（本の注文ワークフロー）、TypeScript のつまずきやすい点、チェックリスト、プロジェクト設定を同梱 |
| スキル | `/dmmf-ts-design` | 新しいワークフローの流れを文書（`docs/workflows/`）に書き、確認待ちで止まる。承認後に型と実装をまとめて書いて確かめる。例: `/dmmf-ts-design 注文をキャンセルする` |
| スキル | `/dmmf-ts-review` | 未コミットの変更（または指定したファイル）をレビュー用エージェントでチェックし、修正を手伝う |
| エージェント | `dmmf-ts-reviewer` | 読み取り専用のレビュアー。違反をルール番号・ファイルと行・修正案付きで報告する |
| フック | 編集後の簡易チェック | `.ts` / `.tsx` ファイルの編集後に grep で違反の疑い（switch の `default`、ドメインでの `as` キャスト・`Date.now()`・`console`・`throw`・`let`・`class`、contracts からの domain の import など）を調べてエージェントに伝える |

## 使い方

1. 新しいワークフローは `/dmmf-ts-design <説明>` でワークフローの文書から設計し、文書を確認して承認する（承認後、型と実装はまとめて書かれる）
2. 実装後やコミット前に `/dmmf-ts-review` でレビューする
3. コンテキストごとに `src/<ctx>/contracts`・`domain`・`infrastructure` の3つのフォルダーをそろえる（`skills/dmmf-typescript/references/project-structure.md`）
4. コマンドは原則ワークフロー、クエリもルールがあればワークフローにする（薄いクエリも domain に置き、ポリシーは必ず通す）。ワークフローは保存まで行い、infrastructure には依存の実装と変換だけを書く。別のコンテキストのものは腐敗防止層でつなぐ（`skills/dmmf-typescript/references/workflow-or-not.md`、`cross-context.md`）
5. 1つのリクエストで複数のコンテキストを更新するときは、イベントとアウトボックスで伝える（`skills/dmmf-typescript/references/cross-context-updates.md`）
6. ルールをコンパイラと lint でも強制したい場合は、`skills/dmmf-typescript/references/project-setup.md` の設定（tsconfig の厳しい設定、ESLint、dependency-cruiser）をプロジェクトに入れる

前提にしている書き方:
- 制約付きの型はブランド型（`Brand<string, "OrderId">`）と、同じ名前のコンパニオンの `create` / `value`
- Result は依存を増やさない自前の小さな型（お手本の `src/lib/result.ts`）で、「失敗なら早期リターン」で合成する
- HTTP の入力の形の確認には zod を使うが、業務ルールはドメインの制約付きの型に書く

## フックの設定

- ドメイン層の判定は、ファイルパスに `/domain/` を含むかどうかで行います。変えたい場合は環境変数 `DMMF_DOMAIN_PATH_PATTERN` に正規表現を設定します
- テスト（`tests/`、`__tests__/`、`*.test.ts`、`*.spec.ts`）、`node_modules`、`dist`、`*.d.ts` は対象外です
- ブランド型を作る `as` キャストは `simple-types.ts` という名前のファイルでだけ許します
- 特定の行を対象外にするには、行末に `// dmmf-ignore: 理由` と書きます
- `common` のファイルが 300 行を超えると分割を提案します。目安は `DMMF_COMMON_MAX_LINES` で変えられます
- 一時的に止めるには `DMMF_HOOK_DISABLED=1` を設定します
- bash が必要です（Windows では Git Bash や WSL）

## 注意

- 同梱のお手本コードは、作成時に `npm run check`（型チェック、ESLint、dependency-cruiser、Vitest）と `npm start` が通ることを確認しています
- TypeScript は 6.0 系にしています。typescript-eslint がまだ TypeScript 7 に対応していないためです（作成時点）
- フックは grep による簡易チェックなので、誤検出や見逃しがあります。正確な検査は ESLint と dependency-cruiser に任せてください
