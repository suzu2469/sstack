---
name: dmmf-ts-design
description: >
  Design a TS workflow doc first, then build it. DMMF.
  This skill should be used when the user wants to design a new domain workflow or use case in TypeScript
  before implementing it, e.g. "/dmmf-ts-design", "ワークフローを設計して", "ワークフローの文書を書いて",
  "型から設計したい", "新しいユースケースのドメインモデルを考えて", "design this workflow".
  It writes a workflow document in the DMMF style and stops for the user's review; after approval
  it writes the types and the implementation together and verifies them.
argument-hint: "[ワークフローの説明 例: 注文をキャンセルする]"
metadata:
  version: "0.2.0"
---

# ワークフローから設計する（/dmmf-ts-design）

対象のワークフロー: $ARGUMENTS

『Domain Modeling Made Functional』の流れに沿って、型より先に**ワークフローの文書**を書き、承認をもらう。
承認は文書で1回だけ取る。承認の後は、型と実装をまとめて書き、チェックとテストを通してから報告する（型だけを見せて承認を待つことはしない。型は実装と合わせて見ないとレビューしきれないため）。

## 手順

1. **ルールとお手本を読む。** `dmmf-typescript` スキルを読み込み、`references/workflow-document.md`（文書の書き方）と、お手本の文書（`examples/order-taking/docs/workflows/README.md` と `place-order.md`）、お手本のコード（`src/ordering/domain/place-order/public-types.ts`・`internal-types.ts`・`implementation.ts`、`src/ordering/domain/common/simple-types.ts`、`src/lib/result.ts`）を読む。`references/project-structure.md` でフォルダー構成も確認する。既存のコードベースに `docs/workflows/` やドメイン層があれば、その命名・フォルダー・共有の型（`ValidationError`、`Result` など）も確認する。

2. **ワークフローにすべきかを判断する。** `dmmf-typescript` スキルのルール11と `references/workflow-or-not.md` に従う。コマンドなら原則ワークフローとして続ける（ルールが少なければ小さなワークフローでよい）。クエリでも、入力の検証・業務上の計算や判定・複数の失敗があればワークフローとして続ける（出力はイベントではなく読み取りの結果）。「見てよいものを絞り込んで返すだけ」のクエリなら、ワークフローにせず、ポリシーを通す薄いクエリとして作ることを提案して止まる。別のコンテキストの情報が必要なら、`dmmf-typescript` スキルの `references/cross-context.md` に従って、必要なものを依存として宣言する。

3. **ドメインを聞き取る。** 次のうち、説明やコードから分からないものだけを質問する（まとめて一度に、最大4問）。
   - トリガーとなるコマンド（またはクエリ）と、その入力項目
   - 誰が操作するか、誰なら実行・閲覧してよいか（業務上の権限）
   - 成功したときに起きること（出力イベント。クエリなら返す結果）と、実行後に他で行う処理（フック）
   - 失敗の種類（エラー）
   - 途中の状態（例：未検証 → 検証済み → 価格計算済み）
   - 外部への依存（存在確認、価格取得、通知など）と、何を保存するか（保存する状態と、他に知らせるイベント）
   - 他のコンテキストの状態も変える必要があるか。ある場合、同時でないと困るのか、少し遅れて整合すればよいのか（ルール15）
   - 各項目の制約（文字数、範囲、形式、必須かどうか）
   - 「AまたはB」になる選択肢と、「少なくとも一方は必須」のような業務ルール
   ユーザーが不在なら、最も自然な解釈で進め、仮定を文書の「決めたこと・未決事項」に書く。

4. **ワークフローの文書を書く。** `references/workflow-document.md` の書き方で `docs/workflows/<ワークフロー名>.md` を書き、`docs/workflows/README.md`（一覧とイベントのつながり）に1行足す。読み込み → 判断 → 保存の順に並べ、保存の後に外の世界へ何かをする（メール送信など）なら、イベントで動く別のワークフローの文書に分ける（ルール7）。型名は括弧の中に添えるだけにし、コードは書かない。

5. **文書を見せて止まる。** 次の形で短くまとめ、承認を待つ。承認されるまで型も実装も書かない。
   - 流れ（ステップの順番と、各ステップで失敗したらどう終わるか）
   - 保存するもの（何をまとめて保存するか）と、出すイベント・その後に動くワークフロー
   - 他のコンテキストへの依存と、どの公開契約につなぐか
   - 新しく出てきた用語（`docs/glossary.md` への追記案）
   - 仮定したこと・決めてほしいこと
   GitHub でレビューしてもらう場合は、文書をフィーチャーブランチにコミットしてプッシュし、ブランチ名と決めてほしい点を報告する。コミットはリポジトリの書式（言語・prefix）に合わせ、ユーザーが作業ディレクトリに置いた無関係のファイルは含めない（パスを指定して add する）。PR はユーザーが頼んだときだけ作る。

6. **承認の後、型と実装をまとめて書く。** `dmmf-typescript` スキルのルールに従い、文書の1行が型や関数の1つに対応するように書く。
   - 型: そのコンテキストの domain（`src/<ctx>/domain/<workflow>/`）に `public-types.ts`（入力・イベント・エラー・ワークフロー本体と依存の関数の型、`<Workflow>Dependencies`）、`internal-types.ts`（途中の状態とステップの関数の型）、`implementation.ts`、`index.ts` を作る。コンテキストがまだなければ `src/<ctx>/contracts`・`domain`・`infrastructure` を作る。新しい制約付きの単純型は、まずワークフローのフォルダーの `simple-types.ts` に置く。
   - 型のファイルの先頭に、文書へのパスをコメントで書く（`// 流れは docs/workflows/<ワークフロー名>.md`）。
   - 実装: 文書のステップと同じ名前・同じ順番の関数にし、ワークフロー本体は読み込み → 判断 → 保存の順に書く（ルール7）。
   - infrastructure: 依存の実装（仮実装でもよい）、DTO の変換、`<ctx>-module.ts` の `compose` での組み立て、エンドポイントやイベントのハンドラー。
   - テスト: ワークフローの単体テスト（依存は関数で渡す）。成功、文書に書いた失敗ごとの結果、失敗したら何も保存しないこと。
   書いている途中で文書と合わないことが分かったら、勝手にコードだけを変えず、文書を直して報告で知らせる（流れが大きく変わるなら、ここで止めて確認する）。

7. **確かめて報告する。** 型チェック・lint・依存の向きの検査・テスト（お手本では `npm run check`）を実行し、`references/checklist.md` で自己点検して、違反を直す。大きな変更では `dmmf-ts-reviewer` エージェントにレビューさせる。報告には次を書く。
   - 文書のステップと、実装の関数・型の対応（ファイルのパス付き）
   - 文書から変えた点と、その理由
   - テストの結果（実行できなかったものは、そう書く）

ユーザーが「型も先に見たい」と言ったときだけ、手順6で型を書いた時点で止めて見せる。
