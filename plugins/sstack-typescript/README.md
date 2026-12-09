# sstack-typescript

sstack（Scott Wlaschin『Domain Modeling Made Functional』のエッセンスを取り込んだ独自のスキル集）の TypeScript 版です。

## 中身

| 種類 | 名前 | 役割 |
|---|---|---|
| スキル | `sstack-typescript` | TypeScript のドメインコードを書く・直す・レビューするときに自動で読み込まれるルール集。お手本コード（本の注文ワークフロー）、TypeScript のつまずきやすい点、チェックリスト、プロジェクト設定を同梱 |
| スキル | `/sstack-ts-design` | 新しいワークフローの流れを文書と Quint の形式仕様（`docs/workflows/`）に書いて検査し、開発者の合意を待って止まる。合意の後は確認せずに、型・実装・テストを最後まで書いて確かめる。例: `/sstack-ts-design 注文をキャンセルする` |
| スキル | `/sstack-ts-review` | 未コミットの変更（または指定したファイル）をレビュー用エージェントでチェックし、修正を手伝う |
| エージェント | `sstack-ts-reviewer` | 読み取り専用のレビュアー。違反をルール番号・ファイルと行・修正案付きで報告する |
| フック | 編集後の簡易チェック | `.ts` / `.tsx` ファイルの編集後に grep で違反の疑い（switch の `default`、ドメインでの `as` キャスト・`Date.now()`・`console`・`throw`・`let`・`class`、contracts からの domain の import など）を調べてエージェントに伝える |

## 使い方

1. 新しいワークフローは `/sstack-ts-design <説明>` でワークフローの文書と形式仕様（Quint）から設計し、仕様と文書を見て合意する。確認を求められるのはこの1回だけで、合意の後は型・実装・テストが最後まで書かれる。形式仕様の検査には Node.js が要る（`npx @informalsystems/quint@0.35.0`。`skills/sstack-typescript/references/formal-spec.md`）
2. 実装後やコミット前に `/sstack-ts-review` でレビューする
3. コンテキストごとに `src/<ctx>/contracts`・`domain`・`infrastructure` の3つのフォルダーをそろえる（`skills/sstack-typescript/references/project-structure.md`）
4. コマンドは原則ワークフロー、クエリもルールがあればワークフローにする（薄いクエリも domain に置き、ポリシーは必ず通す）。ワークフローは保存まで行い、infrastructure には依存の実装と変換だけを書く。別のコンテキストのものは腐敗防止層でつなぐ（`skills/sstack-typescript/references/workflow-or-not.md`、`cross-context.md`）
5. 1つのリクエストで複数のコンテキストを更新するときは、イベントとアウトボックスで伝える（`skills/sstack-typescript/references/cross-context-updates.md`）
6. ルールをコンパイラと lint でも強制したい場合は、`skills/sstack-typescript/references/project-setup.md` の設定（tsconfig の厳しい設定、ESLint、dependency-cruiser）をプロジェクトに入れる

前提にしている書き方:
- 制約付きの型はブランド型（`Brand<string, "OrderId">`）と、同じ名前のコンパニオンの `create` / `value`
- Result は依存を増やさない自前の小さな型（お手本の `src/lib/result.ts`）で、「失敗なら早期リターン」で合成する
- HTTP の入力の形の確認には zod を使うが、業務ルールはドメインの制約付きの型に書く

## フックの設定

- ドメイン層の判定は、ファイルパスに `/domain/` を含むかどうかで行います。変えたい場合は環境変数 `SSTACK_DOMAIN_PATH_PATTERN` に正規表現を設定します
- テスト（`tests/`、`__tests__/`、`*.test.ts`、`*.spec.ts`）、`node_modules`、`dist`、`*.d.ts` は対象外です
- ブランド型を作る `as` キャストは `simple-types.ts` という名前のファイルでだけ許します
- 特定の行を対象外にするには、行末に `// sstack-ignore: 理由` と書きます
- `common` のファイルが 300 行を超えると分割を提案します。目安は `SSTACK_COMMON_MAX_LINES` で変えられます
- 一時的に止めるには `SSTACK_HOOK_DISABLED=1` を設定します
- 旧名（dmmf-skills）のときの `DMMF_*` の環境変数と `// dmmf-ignore: 理由` も、そのまま使えます
- bash が必要です（Windows では Git Bash や WSL）

## 注意

- 同梱のお手本コードは、作成時に `npm run check`（型チェック、ESLint、dependency-cruiser、Vitest）と `npm start` が通ることを確認しています
- TypeScript は 6.0 系にしています。typescript-eslint がまだ TypeScript 7 に対応していないためです（作成時点）
- フックは grep による簡易チェックなので、誤検出や見逃しがあります。正確な検査は ESLint と dependency-cruiser に任せてください
