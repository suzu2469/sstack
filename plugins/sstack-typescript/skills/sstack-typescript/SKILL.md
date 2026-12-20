---
name: sstack-typescript
description: >
  Use when writing TS domain code. Enforces sstack rules.
  This skill should be used whenever TypeScript domain logic is designed, written, changed or reviewed:
  domain types, constrained types, workflows, validation, or business rules in a TypeScript / Node.js project.
  Trigger phrases include "ドメインモデル", "制約付きの型", "ワークフローを実装", "業務ロジック",
  "バリデーション", "DDD", "Domain Modeling Made Functional", "DMMF", "sstack", "implement the workflow",
  "add a domain type". It enforces the Domain Modeling Made Functional style in TypeScript: branded types,
  discriminated unions with exhaustive switches, a small Result type, a pure core and DTO boundaries.
metadata:
  version: "0.1.0"
---

# TypeScript 関数型ドメインモデリング（sstack 流）

sstack（Scott Wlaschin『Domain Modeling Made Functional』のエッセンスを取り込んだ独自のルール）を TypeScript で実践するためのルール。ドメイン層のコードを書く・変更する・レビューするときは必ず従う。

同梱資料（このスキルのディレクトリからの相対パス）:
- `examples/order-taking/` — 本の注文ワークフローを TypeScript で書いたお手本。**新しいコードは必ずこれに倣う。** 書き始める前に、少なくとも `docs/workflows/README.md` と `docs/workflows/place-order.md`・`place-order.qnt`、 `src/ordering/domain/place-order/public-types.ts`、`internal-types.ts`、`implementation.ts`、`src/ordering/domain/common/simple-types.ts`、`src/lib/result.ts` を読む
- `references/typescript-tips.md` — TypeScript でつまずきやすい点（ブランド型、Result の合成、網羅性の検査、readonly、金額の number）
- `references/checklist.md` — レビューチェックリスト
- `references/project-structure.md` — フォルダー構成（コンテキストごとの contracts / domain / infrastructure）と依存の向き
- `references/project-setup.md` — tsconfig・ESLint・dependency-cruiser の設定
- `references/workflow-document.md` — ワークフローの文書の書き方（型や実装より先に書く）
- `references/formal-spec.md` — Quint の形式仕様の書き方と検査（型や実装より先に書き、文書と一緒に開発者と合意する。合意の後は確認せずに最後まで書く）
- `references/workflow-or-not.md` — ワークフローにするか、しないかの判断基準
- `references/cross-context.md` — ワークフローやコンテキストをまたぐ依存の扱い方
- `references/cross-context-updates.md` — 1つのリクエストで複数のコンテキストを更新したいときの扱い方（イベント、アウトボックス、冪等、サガ）
- `references/brownfield-refactor.md` — 既存のリポジトリを組み直す手順（基準の記録、処理の棚卸し、フレームワークの制約の割り当て、段階分け、動作の変化の合意）

## 作業全体の決まり

- **作業の進め方は pstack に従う。** pstack（`/poteto-mode` と、原則のスキル `principle-*`）の手順と原則を土台にし、その上でこのスキルの作業手順とルールを守る。食い違うときは、このスキルを優先する。たとえば pstack は確認を求めずに進めるが、sstack は仕様と文書の合意で1回だけ止まる。pstack が入っていない環境では、このスキルだけに従う。
- **文書を書く前に、コード・テスト・lint に置き換えられないか考える。** 守らせたいことは、まず型・lint・アーキテクチャテスト・単体テスト・Quint の invariant で検査できないか考える。検査できるなら、そちらで守らせて文書には書かない。ルール14の依存の向きをアーキテクチャテストで検査しているのが、その例。機械で検査できないことだけを文書に書き、間違えた例を1つ添える。ワークフローの文書（`docs/workflows/*.md`）は合意に使うので、この決まりの対象外。
- **変更の Why は `docs/adr/` に ADR として残す。** 設計や方針を変えたら、なぜそうしたかを ADR に1件足す。
  - ファイル名は `docs/adr/NNNN-<短い名前>.md` にする。番号は、既存の最大の番号に1を足す。プロジェクトに ADR の書式がすでにあれば、それに合わせる。
  - 書く項目は、状態（採用、または置き換え済み）、状況、決めたこと、選ばなかった案とその理由、結果。
  - What と How は ADR に書かない。それはコード・テスト・コミットメッセージに残す。ワークフローの文書の「決めたこと」には何を決めたかを書き、なぜそう決めたかは ADR に書く。
  - 採用した ADR は書き換えない。方針を変えるときは新しい ADR を足し、古い ADR の状態を「置き換え済み（NNNN）」にする。
  - typo の修正や、挙動も方針も変えない変更には書かない。

## 作業手順（必須）

0. **既存のリポジトリ全体を組み直す依頼なら**、`references/brownfield-refactor.md` の手順で、先に棚卸しの表と段階の計画を作る。最初の段のワークフローの文書と形式仕様を書いて止め、合意を取る。
1. **ワークフローにすべきかを判断する。** ルール11に従う。コマンドは原則ワークフローにする。クエリも、入力の検証・業務上の計算や判定・複数の失敗があればワークフローにする。「見てよいものを絞り込んで返すだけ」のクエリだけを、ポリシーを通す薄いクエリ（domain の小さな関数）として作る。
2. **ワークフローの文書と形式仕様を書く。** 新しいワークフローや流れが変わる修正では、型や実装より先に `docs/workflows/<ワークフロー名>.md` に流れ（入力・出力・失敗・保存・ステップ・依存・イベントのつながり）を書き、同じ流れを Quint の形式仕様 `docs/workflows/<ワークフロー名>.qnt` に書いて、`quint test` と `quint run` を通す。書き方は `references/workflow-document.md` と `references/formal-spec.md`、手順は `/sstack-ts-design`。用語はユビキタス言語（`docs/glossary.md` があればそれ）に合わせる。
3. **仕様と文書を開発者に見せて合意を取る。** 開発者に確認するのはこの1回だけ。守る性質・シナリオ・検査の結果・決めてほしいことをここで全部出す。GitHub でレビューしてもらう場合は、文書と仕様をフィーチャーブランチにコミットしてプッシュし、ブランチ名と決めてほしい点を報告する。コミットはリポジトリの書式（言語・prefix）に合わせ、ユーザーが作業ディレクトリに置いた無関係のファイルは含めない（パスを指定して add する）。PR はユーザーが頼んだときだけ作る。レビュー中に決まった修正は、同じブランチに追加のコミットで載せる。
4. **合意の後は、開発者に確認せずに最後まで書く。** 型・実装・テストをまとめて書く（型だけを見せて待たない）。合意で決めたことの Why は、`docs/adr/` に ADR として書く（上の「作業全体の決まり」）。仕様と文書の1行が型や関数の1つに対応するように書き、型のファイルの先頭に文書と仕様へのパスをコメントで書く。仕様のシナリオと同じ場合を単体テストにも書く。途中で仕様と合わないことが分かっても止まらず、先に仕様と文書を直して検査を通し直し、報告の先頭に書く。
5. 型チェック・lint・依存の向きの検査・テスト（お手本では `npm run check`）と、仕様の `quint test`・`quint run` を実行し、`references/checklist.md` で自己点検して、違反を直してから報告する。既存のリポジトリでは、変更前に記録した基準（既存のエラー件数・スキップ件数）と比べて報告する。報告には、合意から変えた点、仕様・文書のステップと実装の関数・型の対応、シナリオと単体テストの対応を書く。大きな変更では `sstack-ts-reviewer` エージェントにレビューさせ、指摘も開発者に聞かずに扱う（合意した仕様の範囲で直せるものは直し、仕様を変える必要があるものは報告に提案として書く）。

## ルール

### 1. プリミティブを裸で使わない（制約付きの単純型）
- ドメインで `string` / `number` を裸で使わない。`EmailAddress`、`OrderId`、`UnitQuantity` などの型で包む。
- 制約付きの単純型は **ブランド型** にする：`type EmailAddress = Brand<string, "EmailAddress">`（`Brand` はお手本の `src/lib/brand.ts`）。ただの `string` を渡すとコンパイルエラーになる。
- 型と同じ名前の定数（コンパニオン）に `create`（`Result<型, ValidationError>` を返す）と `value` を置き、`as const` を付ける。外からは `create` でしか作れないようにする。
- ブランド型へのキャスト（`as`）は、**`simple-types.ts` という名前のファイルの `create` の中だけ** で行う。他の場所での `as` は lint でエラーにする（`as const` は可）。ワークフロー専用の制約付きの型も、そのワークフローのフォルダーの `simple-types.ts` に置く。
- 例外：外部から来たままの値を表す `Unvalidated*` 型と DTO だけはプリミティブを使ってよい。
- 検証済みの部品だけでできている複合型（`CustomerInfo`、`Address` など）は普通のオブジェクト型でよい。
- 検証するまでもない固定値（既定のアイコン、残高のゼロなど）や、ブランド型の中で閉じた演算（`add` など）は、同じ `simple-types.ts` のコンパニオンの中に限り `as` で定義してよい。
- 制約のない「意味を区別するための包み」（`HtmlString`、`CheckedAddress` など）は、`{ readonly kind: "HtmlString"; readonly html: string }` のようなタグ付きのオブジェクトにする（キャストを使わない）。

### 2. 選択肢は判別共用体で表す
- 「AまたはB」は `kind` で区別するユニオン型（判別共用体）で表す。boolean フラグ、省略可能なフィールドの組み合わせ、種別コードの文字列で表さない。
- 値を持たない選択肢だけなら、文字列リテラルのユニオン（`"Sent" | "NotSent"`）でよい。
- ユニオン型への `switch` には **`default` を書かず**、ケースを列挙する。ケースを追加したときに型チェック（`noImplicitReturns`）と lint（`switch-exhaustiveness-check`）が漏れを指摘できなくなるため。
- `string` や `number` への `switch` では `default` を書く。
- `if (x.kind === "A") ... else ...` で2つ以上のケースを `else` にまとめない。ケースが増えたときに黙って `else` に入るため。

### 3. 不正な状態を表現不可能にする
- 業務ルール（「メールか住所の少なくとも一方は必須」など）は、検証コードより先に型で表現できないか検討する。
- 空であってはならない配列は `readonly [T, ...T[]]` のような型にする。
- ドメインで `!`（non-null の断言）を使わない。`undefined` になりうる場合は型で扱う。

### 4. ライフサイクルの状態ごとに別の型にする
- `Order` に `status` フィールドを持たせるのではなく、`UnvalidatedOrder` → `ValidatedOrder` → `PricedOrder` のように状態ごとに型を分ける。
- 状態遷移は「前の状態の型 → 次の状態の型」の関数にする。途中の状態の型は `internal-types.ts` に置き、ワークフローの `index.ts` からは公開しない。

### 5. ワークフローは関数のパイプライン
- ワークフローは関数の型として定義する：`type PlaceOrderWorkflow = (order: UnvalidatedOrder) => Promise<Result<readonly PlaceOrderEvent[], PlaceOrderError>>`
- 各ステップも関数の型（`type ValidateOrder = ...`）として先に宣言し、実装は `const validateOrder: ValidateOrder = (...) => ...` の形で型に合わせる。
- 依存は先に受け取り、データを受け取る関数を返す（カリー化）：`(checkProductCodeExists, checkAddressExists) => (order) => ...`。ワークフロー全体は依存の一覧（`PlaceOrderDependencies`）を受け取ってワークフローを返す。
- ワークフローは「読み込み → 判断 → 保存」までを行う（ルール7）。ワークフローを呼べば保存まで終わっていて、呼び出し側が保存を忘れられない形にする。
- Result の合成は「失敗なら早期リターン」で書く：`const x = X.create(...); if (!x.ok) return x;`。配列は `traverse`、エラーの型の変換は `mapError` を使う（お手本の `src/lib/result.ts`）。
- 出力イベントやエラーも判別共用体にする。ステップごとのエラー型は、ワークフローのエラー型（`{ kind: "Validation"; error }` など）に包んで返す。

### 6. エラーは Result で返す
- ドメインのエラー（検証失敗、業務ルール違反）は例外にせず `Result` を返す。ドメインで `throw`、`try`/`catch`、`Promise.reject` を使わない（lint で検査）。
- `Promise` が reject するのはインフラの障害だけにする。
- 例外は、インフラ障害と回復不能なプログラミングエラーだけに使い、Infrastructure 層で投げる。

### 7. 副作用は端に寄せる（I/O は依存の関数を通す）
- ドメインのコードは I/O を直接行わない。DB、HTTP（`fetch`）、ファイル、`console`、現在時刻（`Date.now()`、`new Date()`）、乱数（`Math.random()`）、`crypto.randomUUID()`、環境変数（`process.env`）をドメインから直接使わない。
- ドメインは npm パッケージや Node の組み込みモジュールを import しない。使ってよいのは自分の domain と `src/lib`（Result、Brand などの純粋なライブラリ）、`src/shared-kernel`（ValidationError など、意味が完全に同じ小さな型）だけ。
- 依存は関数の型で定義して引数で受け取る（`CheckProductCodeExists`、`GetProductPrice`、`SavePlacedOrder` など）。Infrastructure 層の合成ルート（`<context>-module.ts` の `compose`）で渡す。ドメインにクラス、DI コンテナ、デコレーターを持ち込まない。
- **ワークフローは「読み込み → 判断 → 保存」までを行う。** 読み込みも保存（書き込み）も依存の関数にして、ワークフローの一番外側の関数から呼ぶ。検証・計算・状態遷移などの判断は I/O を含まない純粋関数に分け、単体でテストできるようにする。
- 保存の依存は「状態と、他のコンテキストに知らせるイベントを、まとめて保存する」関数の型にする（`SavePlacedOrder = (order: PendingStockOrder, events) => Promise<void>` など）。全部保存されるか何も保存されないかは、その実装（infrastructure のトランザクションとアウトボックス）が保証する。保存できる状態は型で絞る（引き当て待ちの注文だけ、など）。
- **トランザクションの後に行いたいこと（メール送信など外部への副作用）は、別のワークフローに分ける。** 保存と一緒にイベントをアウトボックスに記録し、コミットの後にそのイベントで動く小さなワークフローで行う（お手本の `acknowledge-order`。本の「長く続くワークフローは、外の世界を待つところで分ける」に当たる）。同じワークフローの中で保存の後に続けて呼ぶと、呼ばれ方によってはコミットの前に実行され、失敗しても送り直されない。
- 外部への副作用を含むワークフローはトランザクションで包まない。2回目の実行は、業務の記録（送ったかどうか）で防ぐ。送信と記録の間で落ちれば2回送られうるので、必要なら送信サービスの冪等キーを使う。
- **infrastructure にアプリケーションの振る舞いを書かない。** infrastructure に書くのは、依存の関数の実装（どう読み書きするか）、DTO と腐敗防止層の変換、技術的な処理（トランザクションの開始、重複配信の除外、アウトボックスの配信）、組み立てとエンドポイントだけ。何を読み、何を判断し、何をいつ保存するかは domain に書く。

### 8. 境界では DTO を使う
- API・DB・メッセージのシリアライズにはドメイン型を使わず DTO を使う。DTO はプリミティブ・配列・`null` だけを持つ（ブランド型や判別共用体をそのまま JSON に出さない）。
- 外から来た `unknown` は、Infrastructure 層で zod などを使って DTO の**形**（オブジェクトか、文字列か、数値か）だけを確かめる。文字数・形式・範囲などの業務ルールは zod に書かず、ドメインの制約付きの型で検証する。
- DTO → 未検証のドメイン型は常に成功する変換、未検証 → ドメイン型は検証付きの変換（`Result` を返す）、ドメイン型 → DTO は常に成功する変換にする。変換コードは Infrastructure 層に置く。

### 9. ユビキタス言語
- 型名・関数名・イベント名はドメインエキスパートの用語に合わせる。`Manager`、`Helper`、`Data`、`Info`、`Processor`、`Service` など技術的な名前をドメインに持ち込まない。
- 新しい用語が出たら `docs/glossary.md` への追記を提案する。

### 10. 不変性と関数中心
- ドメインのフィールドはすべて `readonly`、配列は `readonly T[]` にする。
- ドメインで `let`、ループ文（`for`、`while`）、配列やオブジェクトの書き換え（`push`、`splice`、代入）を使わない。`map` / `filter` / `reduce` とスプレッド構文で新しい値を作る（lint で検査）。
- ドメインはクラスや継承ではなく、型・判別共用体・関数で書く。型は `interface` ではなく `type` で書く。

### 11. ワークフローにするかどうか
- 判断は「その処理にどれだけ業務ルールがあるか」で決める。コマンドかクエリかは出発点（初期値）であって、結論ではない。
- **コマンド（状態を変える処理）は、原則ワークフローにする。** 権限の確認、周辺のデータから見て実行してよいかの判定、実行後に知らせること（イベント）が、ほとんどのコマンドにあるため。ルールが少なければ、ステップの少ない小さなワークフローでよい。ワークフローにしないのは、本当にルールが何もない場合だけ。
- **クエリ（読み取り）でも、ルールがあればワークフローにする。** 入力の検証が必要（検索条件の制約など）、業務上の計算や判定がある（見積もり、料金計算、資格の判定など）、失敗のしかたが複数あり呼び出し側に区別して返したい、複数のステップを順に行う、のどれかがあればワークフローにする。出力はイベントではなく読み取りの結果にする。「クエリだからワークフローにしない」という判断はしない。
- **「見てよいものを絞り込んで返すだけ」のクエリは薄く作ってよい。** 読み込みの関数を受け取る小さな関数として domain に置く（ワークフローのように public-types / implementation などにファイルを分けなくてよい。お手本の `src/catalog/domain/product-queries.ts`）。何を返すかもアプリケーションの振る舞いなので、infrastructure には書かない。infrastructure に書くのは読み込みの実装と DTO への変換だけ。権限や公開範囲の判定は必ずドメインのポリシー（純粋関数）を通し、操作している人（Actor）を必ず受け取る。ポリシーを通さずにデータを返す入口を作らない。
- 権限は二つに分ける。「どのロールがこの API を呼べるか」のような粗い判定は入口（エンドポイント）でよい。「所有者だけ」「この状態のときだけ」のような業務上の権限は、操作している人をコマンドやクエリの入力に含め、ワークフローやポリシーで判定する。
- 実行後のフック処理（通知、別のデータの更新など）は、ワークフローの中で直接呼ばず、ワークフローが返すイベントを受けて行う。
- 薄く作ったクエリにルールが増えてきたら、その時点でワークフローに格上げする。
- 詳細は `references/workflow-or-not.md`。

### 12. ワークフローやコンテキストをまたぐ依存
- ワークフローから別のワークフローを呼ばない。別のワークフローの `internal-types.ts` や `implementation.ts` を import しない。共通の処理は `common` の純粋関数に、共通の型は `common` に切り出す。
- 別のコンテキストの内部（domain、infrastructure、テーブル）を直接使わない。import してよいのは相手の contracts だけ。
- 別のコンテキストのものが必要なら、使う側が必要なものだけを自分の言葉で関数の型として宣言し、自分の Infrastructure 層の腐敗防止層（アダプター）で相手の contracts につなぐ。
- 処理の結果を別のコンテキストに知らせるときは、呼び出しではなくイベントを使う。
- コンテキストごとに似た型ができるのは意図的な重複。共有するのは本当に意味が同じ小さな型だけにする（共有カーネル）。
- 詳細は `references/cross-context.md`。

### 13. 共通化の運用（common を肥大化させない）
- 共通化は2回目から。型や関数は最初は使うワークフローのフォルダーの中に置き、2つ目のワークフローで本当に必要になってから `common` に移す。「いずれ使いそう」で先に移さない。
- `common` の中は、ドメインの概念の名前（`addressing.ts`、`pricing.ts`、`customer-identity.ts` など）でファイルを分ける。`utils`、`helpers`、`misc`、`extensions` のような何でも入る名前は付けない。
- 制約付きの型は寄せてよいが、処理（関数）の共通化は慎重にする。ワークフローごとに要件が分かれ始めたら、無理に共通化せずそれぞれのワークフローに戻す。
- 1つのワークフローでしか使われなくなったものは、そのワークフローに戻す。
- `common` のファイルが大きくなった（目安 300 行）ら、概念ごとの分割を提案する。特定の概念ばかり増え続けるなら、その概念を別のコンテキストに切り出すことを提案する。
- `common` は個々のワークフローを import しない。
- 詳細は `references/cross-context.md` の「common を肥大化させない」。

### 14. フォルダー構成と依存の向き
- 境界づけられたコンテキストごとに `src/<context>/contracts`、`src/<context>/domain`、`src/<context>/infrastructure` の3つのフォルダーを作り、`src/host` は各コンテキストの入口を呼ぶだけにする。
- どのコンテキストも層の役割は同じにする。アプリケーションの振る舞い（ワークフロー、薄いクエリ、ポリシー）は domain、依存の関数の実装・腐敗防止層・DTO の変換・技術的な処理・組み立て・エンドポイントは infrastructure、他のコンテキストへの公開は contracts（ルール7）。ワークフローのないコンテキストでも、薄いクエリとポリシーは domain に置き、構成は変えない。
- 依存の向き：domain は自分自身と `src/lib`、`src/shared-kernel` 以外に依存しない。contracts は自分自身と `src/lib` 以外に依存しない。infrastructure は自分の domain と contracts、他のコンテキストの contracts、`src/lib`、`src/shared-kernel`、`src/messaging`、npm パッケージだけに依存する。host は各コンテキストの infrastructure と `src/messaging` だけに依存する。
- エンドポイントがモジュールの読み込み時に定義されるフレームワーク（TanStack Start の `createServerFn` など）では、エンドポイントを host の薄い入口に置き、host の合成ルートで組み立てたサービスを呼ぶ。infrastructure に置くと、他のコンテキストの実装を受け取る正しい方法がないため（`references/brownfield-refactor.md` の手順5）。UI が使う DTO の型も、この入口から再エクスポートする（host が contracts に直接依存しないように）。
- 依存の向きは dependency-cruiser で検査し、テスト（`tests/architecture.test.ts`）からも実行する。フォルダー名の規則に沿っていれば、新しいコンテキストも自動で検査の対象になる。
- コンテキストが大きくなったら、npm workspaces でコンテキストや層ごとのパッケージに分けてもよい。その場合も名前と依存の向きは同じにそろえる。
- 詳細は `references/project-structure.md`。

### 15. ドメインをまたぐ更新
- 1つのトランザクションで更新するのは1つのコンテキストだけにする。他のコンテキストの状態を変えたいときは、ワークフローが返すイベントで伝え、受け取った側が自分のワークフローで更新する（結果整合）。
- イベントは、状態の保存と同じトランザクションでアウトボックスに記録し、コミット後に配信する。保存とイベントの送信を別々に行わない（片方だけ成功するのを防ぐ）。
- イベントは少なくとも1回届く（重複がありうる）。受け取る側は、処理済みのメッセージ ID を自分の状態と同じトランザクションで記録し、冪等にする。
- イベントを受け取るハンドラー（infrastructure）がするのは、トランザクションを始める・`receiveOnce` で重複を除く・腐敗防止層で変換する・ワークフローを呼ぶ、だけ。読み込みから保存までを1つのトランザクションにするため、そのトランザクションを使う依存の実装を渡して、トランザクションごとにワークフローを組み立てる（お手本の `applyStockReservationIn`）。
- ワークフローが返したドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。例外（インフラの障害）だけがトランザクションごと取り消され、もう一度配信される。
- 待っている間の状態（在庫の引き当て待ちなど）は、業務上の正式な状態としてドメインの型で表す（ルール4）。相手から届いた業務上の失敗（在庫不足など）は、エラーではなくイベントとして扱う。
- 受け取ったイベントは、受け取る側の infrastructure の腐敗防止層で自分の言葉に変換してからワークフローに渡す（ルール12）。公開するイベントは contracts に置く。
- 同じ DB で、どうしても同時に更新しなければ業務が成り立たない場合だけ、プロセス層で1つのトランザクションを始め、そのトランザクションを使う依存を渡して複数のコンテキストのワークフローを順に呼んでよい。例外として扱い、理由をコメントに書く。
- DB やサービスが分かれている場合は、サガ（失敗したら前の手順を取り消すイベント）で整合させる。取り消しの流れも状態とイベントとして設計する。
- 2つのコンテキストをいつも同時に更新したくなるなら、境界の引き方を見直す。
- 詳細は `references/cross-context-updates.md`。

## プロジェクト設定

tsconfig の厳しい設定、ESLint のルール、dependency-cruiser の設定が未導入なら、`references/project-setup.md` の内容の追加を提案する。
既存のプロジェクトでは、全体の tsconfig は変えずに、domain 専用の tsconfig で強制する。lint が ESLint でない（Biome など）場合、ESLint を domain だけに足すかはユーザーに聞く。勝手に lint ツールを増やさない。

## 編集時の簡易チェック

このプラグインは `.ts` / `.tsx` ファイルの編集後に grep ベースの簡易チェックを行い、違反の疑いを伝えてくる。本当に違反なら直す。誤検出（string への `switch` の `default` など）で、その行に正当な理由がある場合は、行末に `// sstack-ignore: 理由` と書いて対象外にしてよい。理由のない `sstack-ignore` は書かない。プロジェクトに ESLint の設定があれば、そちらの結果を優先する。

- **フックが動かない環境（Hermes Agent など）では**：domainのファイルを書いたら、このスキルのフォルダーから見て `../../hooks/scripts/check-sstack-typescript.sh` にあるスクリプトを、ファイルごとに手で流す：`printf '{"tool_input":{"file_path":"%s"}}' "<絶対パス>" | bash <このスキルのフォルダー>/../../hooks/scripts/check-sstack-typescript.sh`。何も出力しなければ問題なし、`"decision": "block"` の JSON が出たら、その `reason` が指摘。

- スクリプトは `default` という語を switch の default として拾う。コンパニオンのメンバーに `default` という名前を付けない（`whenOmitted` など、意味のある名前にする）。`sstack-ignore` で黙らせるより名前を変えるほうが読みやすい。
