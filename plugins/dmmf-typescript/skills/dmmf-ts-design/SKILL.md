---
name: dmmf-ts-design
description: >
  Use to design TS workflow types first. DMMF, no impl.
  This skill should be used when the user wants to design a new domain workflow or use case in TypeScript
  before implementing it, e.g. "/dmmf-ts-design", "ワークフローを設計して", "型から設計したい",
  "新しいユースケースのドメインモデルを考えて", "design the types for this workflow".
  It produces type definitions only (no implementation) and stops for the user's review.
argument-hint: "[ワークフローの説明 例: 注文をキャンセルする]"
metadata:
  version: "0.1.0"
---

# 型から設計する（/dmmf-ts-design）

対象のワークフロー: $ARGUMENTS

『Domain Modeling Made Functional』の流れに沿って、**型だけ**を設計する。実装は書かない。

## 手順

1. **ルールとお手本を読む。** `dmmf-typescript` スキルを読み込み、そのお手本（`examples/order-taking/src/ordering/domain/place-order/public-types.ts` と `internal-types.ts`、`src/ordering/domain/common/simple-types.ts`、`src/lib/result.ts`）を読む。`dmmf-typescript` スキルの `references/project-structure.md` でフォルダー構成も確認する。既存のコードベースにドメイン層があれば、その命名・フォルダー・共有の型（`ValidationError`、`Result` など）も確認する。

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
   ユーザーが不在なら、最も自然な解釈で進め、仮定を設計メモに書く。

4. **型を書く。** お手本と同じ構成で、そのコンテキストの domain（`src/<ctx>/domain/<workflow>/`）に次を作る。コンテキストがまだなければ、`src/<ctx>/contracts`、`src/<ctx>/domain`、`src/<ctx>/infrastructure` の3つを作る。
   - `public-types.ts`：未検証の入力（`Unvalidated*`、ここだけプリミティブ可）、出力イベントの判別共用体、エラーの判別共用体、ワークフロー本体の関数の型、依存の関数の型と依存の一覧（`<Workflow>Dependencies`）。コマンドなら、保存の依存（状態と他に知らせるイベントをまとめて保存する関数の型。例：`SavePlacedOrder = (order: PendingStockOrder, events: readonly PlaceOrderEvent[]) => Promise<void>`）も依存に含める。ワークフローは読み込み → 判断 → 保存までを行う
   - `internal-types.ts`：途中の状態の型と、各ステップの関数の型（例：`type PriceOrder = (getProductPrice: GetProductPrice) => (order: ValidatedOrder) => Result<PricedOrder, PricingError>`）
   - 新しい制約付きの単純型が必要なら、まずそのワークフローのフォルダーの `simple-types.ts` に追加する（ブランド型 + 同名のコンパニオンの `create` / `value`。2つ目のワークフローで必要になったら `common/simple-types.ts` に移す）。`create` の本体は `err({ fieldName, message: "未実装" })` でよい（実装フェーズで置き換える）
   - フィールドはすべて `readonly`、配列は `readonly T[]`、型は `type` で書く
   - 各ステップの実装（`implementation.ts`）は**書かない**。`index.ts` は `export type * from "./public-types";` だけにしておく

5. **型チェックが通るか確認する。** `tsc --noEmit`（お手本では `npm run typecheck`）が使えれば実行し、型の誤りを直す。

6. **設計メモを提示して止まる。** 次の形で短くまとめ、ユーザーの確認を待つ。承認されるまで実装に進まない。
   - 状態の流れ（例：`UnvalidatedOrder → ValidatedOrder → PricedOrder`）
   - ワークフローのシグネチャ（入力 → 出力イベント / エラー）
   - 依存（I/O）の一覧（読み込み・保存・外部サービス）。別のコンテキストへの依存は、どの contracts に腐敗防止層でつなぐ想定かも書く
   - 他のコンテキストに伝えるイベントと、受け取るイベント。待っている間の状態をどの型で表すか（ルール15）
   - 型で表現した業務ルール（どの判別共用体や制約付きの型で表したか）
   - 新しく出てきた用語（`docs/glossary.md` への追記案）
   - 仮定したこと・確認したいこと

承認後に実装を頼まれたら、`dmmf-typescript` スキルのルールに従って `implementation.ts` と制約付きの型の `create` を実装して `"未実装"` をすべて置き換え、`index.ts` からワークフローの関数を公開する。あわせて、コンテキストの infrastructure にインフラの実装（仮実装でもよい）を用意し、`<ctx>-module.ts` の `compose` で依存を渡してワークフローを組み立て、`mapEndpoints` にエンドポイントを足す。最後に型チェック・lint・依存の向きの検査・テストを実行する。
