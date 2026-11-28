---
name: dmmf-design
description: >
  Use to design C# workflow types first. DMMF, no impl.
  This skill should be used when the user wants to design a new domain workflow or use case in C#
  before implementing it, e.g. "/dmmf-design", "ワークフローを設計して", "型から設計したい",
  "新しいユースケースのドメインモデルを考えて", "design the types for this workflow".
  It produces type definitions only (no implementation) and stops for the user's review.
argument-hint: "[ワークフローの説明 例: 注文をキャンセルする]"
metadata:
  version: "0.1.0"
---

# 型から設計する（/dmmf-design）

対象のワークフロー: $ARGUMENTS

『Domain Modeling Made Functional』の流れに沿って、**型だけ**を設計する。実装は書かない。

## 手順

1. **ルールとお手本を読む。** `dmmf-csharp` スキルを読み込み、そのお手本（`examples/order-taking/src/Ordering.Domain/PlaceOrder/PublicTypes.cs` と `InternalTypes.cs`、`Common/SimpleTypes.cs`）を読む。`dmmf-csharp` スキルの `references/project-structure.md` でプロジェクト構成も確認する。既存のコードベースにドメイン層があれば、その命名・名前空間・共有カーネル（Result 型など）も確認する。

2. **ワークフローにすべきかを判断する。** `dmmf-csharp` スキルのルール11と `references/workflow-or-not.md` に従う。コマンドなら原則ワークフローとして続ける（ルールが少なければ小さなワークフローでよい）。クエリでも、入力の検証・業務上の計算や判定・複数の失敗があればワークフローとして続ける（出力はイベントではなく読み取りの結果）。「見てよいものを絞り込んで返すだけ」のクエリなら、ワークフローにせず、ポリシーを通す薄いクエリとして作ることを提案して止まる。別のコンテキストの情報が必要なら、`dmmf-csharp` スキルの `references/cross-context.md` に従って、必要なものを依存として宣言する。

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

4. **型を書く。** お手本と同じ構成で、そのコンテキストの Domain プロジェクト（`X.Domain/<ワークフロー名>/`）に次を作る。コンテキストがまだなければ、`X.Contracts`、`X.Domain`、`X.Infrastructure` の3つを作る。
   - `PublicTypes.cs`：未検証の入力（`Unvalidated*`、ここだけプリミティブ可）、出力イベントの union、エラーの union、ワークフロー本体の delegate、依存の delegate。コマンドなら、保存の依存（状態と他に知らせるイベントをまとめて保存する delegate。例：`public delegate Task SavePlacedOrder(PendingStockOrder order, IReadOnlyList<PlaceOrderEvent> events);`）も依存に含める。ワークフローは読み込み → 判断 → 保存までを行う
   - `InternalTypes.cs`：途中の状態の型（`internal`）と、各ステップの delegate（例：`internal delegate Result<PricedOrder, PricingError> PriceOrder(GetProductPrice getProductPrice, ValidatedOrder order);`）
   - 新しい制約付きの単純型が必要なら共有カーネルに追加する。`Create` の本体は `=> throw new NotImplementedException();` でよい（実装フェーズで置き換える）
   - ステップの関数本体やワークフローの実装は**書かない**

5. **ビルドが通るか確認する。** `dotnet build` が使えれば実行し、型の誤りを直す。

6. **設計メモを提示して止まる。** 次の形で短くまとめ、ユーザーの確認を待つ。承認されるまで実装に進まない。
   - 状態の流れ（例：`UnvalidatedOrder → ValidatedOrder → PricedOrder`）
   - ワークフローのシグネチャ（入力 → 出力イベント / エラー）
   - 依存（I/O）の一覧（読み込み・保存・外部サービス）。別のコンテキストへの依存は、どの公開 API に腐敗防止層でつなぐ想定かも書く
   - 他のコンテキストに伝えるイベントと、受け取るイベント。待っている間の状態をどの型で表すか（ルール15）
   - 型で表現した業務ルール（どの union や制約型で表したか）
   - 新しく出てきた用語（`docs/glossary.md` への追記案）
   - 仮定したこと・確認したいこと

承認後に実装を頼まれたら、`dmmf-csharp` スキルのルールに従って `Workflow.cs` 相当を実装し、`NotImplementedException` をすべて置き換える。あわせて、`dmmf-csharp` スキルの `references/composition-root.md` に従って、コンテキストの Infrastructure 層に `Add<ワークフロー名>Workflow()` とインフラの実装（仮実装でもよい）を用意し、`<Context>Module` の `Add<Context>()` から呼んでエンドポイントを足す。
