---
name: sstack-ts-design
description: >
  Spec a TS workflow in Quint, agree, then build. sstack.
  This skill should be used when the user wants to design a new domain workflow or use case in TypeScript
  before implementing it, e.g. "/sstack-ts-design", "ワークフローを設計して", "ワークフローの文書を書いて",
  "形式仕様を書いて", "Quint で仕様を書いて", "型から設計したい", "新しいユースケースのドメインモデルを考えて",
  "design this workflow". It writes a workflow document and a Quint formal spec, checks the spec, and stops
  once for the developer's agreement; after agreement it writes the types, the implementation and the tests
  to the end without asking again, and verifies them.
argument-hint: "[ワークフローの説明 例: 注文をキャンセルする]"
metadata:
  version: "0.3.0"
---

# ワークフローから設計する（/sstack-ts-design）

対象のワークフロー: $ARGUMENTS

『Domain Modeling Made Functional』の流れに沿って、型より先に**ワークフローの文書**と **Quint の形式仕様**を書き、検査を通してから開発者と合意する。
開発者に確認するのは、この合意の1回だけ。合意の後は、型・実装・テストを最後まで書き、チェックを通してから報告する。途中で止まって確認を求めない（型だけを見せて待つこともしない）。

## 手順

1. **ルールとお手本を読む。** `sstack-typescript` スキルを読み込み、`references/workflow-document.md`（文書の書き方）と `references/formal-spec.md`（形式仕様の書き方）、お手本の文書と仕様（`examples/order-taking/docs/workflows/README.md`・`place-order.md`・`place-order.qnt`・`event-flow.qnt`）、お手本のコード（`src/ordering/domain/place-order/public-types.ts`・`internal-types.ts`・`implementation.ts`、`src/ordering/domain/common/simple-types.ts`、`src/lib/result.ts`）を読む。`references/project-structure.md` でフォルダー構成も確認する。既存のコードベースに `docs/workflows/` やドメイン層があれば、その命名・フォルダー・共有の型（`ValidationError`、`Result` など）も確認する。`docs/adr/` があれば、関係する ADR も読む。`npx @informalsystems/quint@0.35.0 --version` で Quint が動くかも確かめる。

2. **ワークフローにすべきかを判断する。** `sstack-typescript` スキルのルール11と `references/workflow-or-not.md` に従う。コマンドなら原則ワークフローとして続ける（ルールが少なければ小さなワークフローでよい）。クエリでも、入力の検証・業務上の計算や判定・複数の失敗があればワークフローとして続ける（出力はイベントではなく読み取りの結果）。「見てよいものを絞り込んで返すだけ」のクエリなら、ワークフローにせず、ポリシーを通す薄いクエリとして作ることを提案して止まる（この提案への返事が、合意の1回になる）。別のコンテキストの情報が必要なら、`sstack-typescript` スキルの `references/cross-context.md` に従って、必要なものを依存として宣言する。

3. **ドメインを聞き取る。** 次のうち、説明やコードから分からないものだけを質問する（まとめて一度に、最大4問）。合意の後は聞かないので、聞くならここか手順6で聞く。
   - トリガーとなるコマンド（またはクエリ）と、その入力項目
   - 誰が操作するか、誰なら実行・閲覧してよいか（業務上の権限）
   - 成功したときに起きること（出力イベント。クエリなら返す結果）と、実行後に他で行う処理（フック）
   - 失敗の種類（エラー）
   - 途中の状態（例：未検証 → 検証済み → 価格計算済み）
   - 外部への依存（存在確認、価格取得、通知など）と、何を保存するか（保存する状態と、他に知らせるイベント）
   - 他のコンテキストの状態も変える必要があるか。ある場合、同時でないと困るのか、少し遅れて整合すればよいのか（ルール15）
   - 各項目の制約（文字数、範囲、形式、必須かどうか）
   - 「AまたはB」になる選択肢と、「少なくとも一方は必須」のような業務ルール
   開発者が不在なら、最も自然な解釈で進め、仮定を文書の「決めたこと・未決事項」と仕様の見出しの前提に書く。

4. **ワークフローの文書を書く。** `references/workflow-document.md` の書き方で `docs/workflows/<ワークフロー名>.md` を書き、`docs/workflows/README.md`（一覧とイベントのつながり）に1行足す。読み込み → 判断 → 保存の順に並べ、保存の後に外の世界へ何かをする（メール送信など）なら、イベントで動く別のワークフローの文書に分ける（ルール7）。型名は括弧の中に添えるだけにし、コードは書かない。

5. **形式仕様を書いて検査する。** `references/formal-spec.md` の書き方で `docs/workflows/<ワークフロー名>.qnt` を書く（データ・依存・ステップ・保存される状態・1回の実行・守る性質・届いてほしい結果・シナリオ）。コンテキストをまたいでイベントでつながるなら、`docs/workflows/event-flow.qnt` にも足す。`quint typecheck`・`quint test`・`quint run` を通し、新しく書いた性質はわざと壊して違反が出ることを確かめる。違反が出たら反例を読み、仕様か文書を直す（業務の判断が要るものは、手順6の「決めてほしいこと」にする）。Quint が動かない環境なら、仕様を書いたうえで、検査できなかったことを手順6で伝える。

6. **仕様と文書を見せて、合意を取る（止まるのはここだけ）。** `references/formal-spec.md` の「合意を取るときに見せるもの」の形で短くまとめる。
   - 流れ（ステップの順番と、各ステップで失敗したらどう終わるか）
   - 保存するものと状態の遷移、出すイベントとその後に動くワークフロー
   - 守る性質（`invariant` を1行ずつ）とシナリオ（`run` の一覧）
   - 検査の結果（件数、各 `observation` に届いた数、検査で見つけて直したこと）
   - 他のコンテキストへの依存と、どの公開契約につなぐか
   - 新しく出てきた用語（`docs/glossary.md` への追記案）
   - 仮定したこと・決めてほしいこと（おすすめを先に書く）
   合意されるまで型も実装も書かない。決めてほしいことに答えがないまま合意されたら、おすすめで進める。
   GitHub でレビューしてもらう場合は、文書と仕様をフィーチャーブランチにコミットしてプッシュし、ブランチ名と決めてほしい点を報告する。コミットはリポジトリの書式（言語・prefix）に合わせ、ユーザーが作業ディレクトリに置いた無関係のファイルは含めない（パスを指定して add する）。PR はユーザーが頼んだときだけ作る。

7. **合意の後は、開発者に確認せずに最後まで書く。** `sstack-typescript` スキルのルールに従い、仕様と文書の1行が型や関数の1つに対応するように書く（対応は `references/formal-spec.md` の「仕様から型への対応」）。
   - ADR: 合意で決めたこと（決めてほしいことへの答え、仮定のまま進めたこと、選ばなかった案）の理由を、`docs/adr/NNNN-<短い名前>.md` に書く。途中で合意から変えたことも、理由を ADR に書く。書き方は `sstack-typescript` スキルの「作業全体の決まり」。
   - 型: そのコンテキストの domain（`src/<ctx>/domain/<workflow>/`）に `public-types.ts`（入力・イベント・エラー・ワークフロー本体と依存の関数の型、`<Workflow>Dependencies`）、`internal-types.ts`（途中の状態とステップの関数の型）、`implementation.ts`、`index.ts` を作る。コンテキストがまだなければ `src/<ctx>/contracts`・`domain`・`infrastructure` を作る。新しい制約付きの単純型は、まずワークフローのフォルダーの `simple-types.ts` に置く。
   - 型のファイルの先頭に、文書と仕様へのパスをコメントで書く（`// 流れは docs/workflows/<ワークフロー名>.md、守る性質は docs/workflows/<ワークフロー名>.qnt（形式仕様）`）。
   - 実装: 仕様と文書のステップと同じ名前・同じ順番の関数にし、ワークフロー本体は読み込み → 判断 → 保存の順に書く（ルール7）。
   - infrastructure: 依存の実装（仮実装でもよい）、DTO の変換、`<ctx>-module.ts` の `compose` での組み立て、エンドポイントやイベントのハンドラー。
   - テスト: ワークフローの単体テスト（依存は関数で渡す）。仕様のシナリオ（`run`）と同じ場合を、成功も失敗もすべて書く。失敗したら何も保存しないことも確かめる。
   途中で仕様と合わないことが分かっても、止まって聞かない。先に仕様と文書を直して検査を通し直し、それに合わせてコードを書く。合意した性質を弱める・流れを変えることになっても、合意に最も近い形で進め、手順8の報告の先頭に書く。実装の範囲の外の操作（デプロイ、本番のデータの変更、課金される外部サービスの呼び出し）は、頼まれていなければしない。

8. **確かめて報告する。** 型チェック・lint・依存の向きの検査・テスト（お手本では `npm run check`）と、仕様の `quint test`・`quint run` を実行し、`references/checklist.md` で自己点検して、違反を直す。大きな変更では `sstack-ts-reviewer` エージェントにレビューさせ、指摘も開発者に聞かずに扱う（合意した仕様の範囲で直せるものは直す。仕様を変える必要があるものは直さず、報告の「提案」に書く）。報告には次を書く。
   - 合意から変えた点と、その理由（なければ「なし」）
   - 足した ADR のパス（なければ「なし」）
   - 仕様・文書のステップと、実装の関数・型の対応（ファイルのパス付き）
   - 仕様のシナリオと、単体テストの対応
   - 検査とテストの結果（実行できなかったものは、そう書く）
   - 提案（レビューなどで見つかった、仕様を変える必要がある改善）

合意の後に止まるのは、開発者が自分から止めたときだけ。
