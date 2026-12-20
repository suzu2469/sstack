---
name: sstack-csharp
description: >
  Use when writing C# domain code. Enforces sstack rules.
  This skill should be used whenever C# domain logic is designed, written, changed or reviewed:
  domain types, value objects, entities, workflows, use cases, validation, or business rules in a
  .NET project. Trigger phrases include "ドメインモデル", "値オブジェクト", "ワークフローを実装",
  "業務ロジック", "バリデーション", "DDD", "Domain Modeling Made Functional", "DMMF", "sstack",
  "implement the workflow", "add a domain type". It enforces the Domain Modeling Made Functional
  style in C# 15 with union types, Result, a pure core and DTO boundaries.
metadata:
  version: "0.1.0"
---

# C# 関数型ドメインモデリング（sstack 流）

sstack（Scott Wlaschin『Domain Modeling Made Functional』のエッセンスを取り込んだ独自のルール）を C# 15 で実践するためのルール。ドメイン層のコードを書く・変更する・レビューするときは必ず従う。

同梱資料（このスキルのディレクトリからの相対パス）:
- `examples/order-taking/` — 本の注文ワークフローを C# 15 で書いたお手本。**新しいコードは必ずこれに倣う。** 書き始める前に、少なくとも `docs/workflows/README.md` と `docs/workflows/place-order.md`・`place-order.qnt`、 `src/Ordering.Domain/PlaceOrder/PublicTypes.cs` と `Workflow.cs`、`Common/SimpleTypes.cs` を読む
- `references/union-types.md` — C# 15 の union 型の注意点
- `references/checklist.md` — レビューチェックリスト
- `references/project-structure.md` — プロジェクト構成（コンテキストごとの Contracts / Domain / Infrastructure）と依存の向き
- `references/project-setup.md` — ビルド設定・禁止 API・アーキテクチャテストの入れ方
- `references/composition-root.md` — .NET の DI で合成ルートを組み立てる方法
- `references/workflow-document.md` — ワークフローの文書の書き方（型や実装より先に書く）
- `references/formal-spec.md` — Quint の形式仕様の書き方と検査（型や実装より先に書き、文書と一緒に開発者と合意する。合意の後は確認せずに最後まで書く）
- `references/workflow-or-not.md` — ワークフローにするか、しないかの判断基準
- `references/cross-context.md` — ワークフローやコンテキストをまたぐ依存の扱い方
- `references/cross-context-updates.md` — 1つのリクエストで複数のコンテキストを更新したいときの扱い方（イベント、アウトボックス、冪等、サガ）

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

1. **ワークフローにすべきかを判断する。** ルール11に従う。コマンドは原則ワークフローにする。クエリも、入力の検証・業務上の計算や判定・複数の失敗があればワークフローにする。「見てよいものを絞り込んで返すだけ」のクエリだけを、ポリシーを通す薄いクエリ（Domain の小さな関数）として作る。
2. **ワークフローの文書と形式仕様を書く。** 新しいワークフローや流れが変わる修正では、型や実装より先に `docs/workflows/<ワークフロー名>.md` に流れ（入力・出力・失敗・保存・ステップ・依存・イベントのつながり）を書き、同じ流れを Quint の形式仕様 `docs/workflows/<ワークフロー名>.qnt` に書いて、`quint test` と `quint run` を通す。書き方は `references/workflow-document.md` と `references/formal-spec.md`、手順は `/sstack-cs-design`。用語はユビキタス言語（`docs/glossary.md` があればそれ）に合わせる。
3. **仕様と文書を開発者に見せて合意を取る。** 開発者に確認するのはこの1回だけ。守る性質・シナリオ・検査の結果・決めてほしいことをここで全部出す。GitHub でレビューしてもらう場合は、文書と仕様をフィーチャーブランチにコミットしてプッシュし、ブランチ名と決めてほしい点を報告する。コミットはリポジトリの書式（言語・prefix）に合わせ、ユーザーが作業ディレクトリに置いた無関係のファイルは含めない（パスを指定して add する）。PR はユーザーが頼んだときだけ作る。レビュー中に決まった修正は、同じブランチに追加のコミットで載せる。
4. **合意の後は、開発者に確認せずに最後まで書く。** 型・実装・テストをまとめて書く（型だけを見せて待たない）。合意で決めたことの Why は、`docs/adr/` に ADR として書く（上の「作業全体の決まり」）。仕様と文書の1行が型や関数の1つに対応するように書き、型のファイルの先頭に文書と仕様へのパスをコメントで書く。仕様のシナリオと同じ場合を単体テストにも書く。途中で仕様と合わないことが分かっても止まらず、先に仕様と文書を直して検査を通し直し、報告の先頭に書く。
5. `dotnet build` と `dotnet test`と、仕様の `quint test`・`quint run` を実行し、`references/checklist.md` で自己点検して、違反を直してから報告する。報告には、合意から変えた点、仕様・文書のステップと実装の関数・型の対応、シナリオと単体テストの対応を書く。大きな変更では `sstack-cs-reviewer` エージェントにレビューさせ、指摘も開発者に聞かずに扱う（合意した仕様の範囲で直せるものは直し、仕様を変える必要があるものは報告に提案として書く）。

## ルール

### 1. プリミティブを裸で使わない（制約付きの単純型）
- ドメインで `string` / `int` / `decimal` / `Guid` を裸で使わない。`EmailAddress`、`OrderId`、`UnitQuantity` などの型で包む。
- 生成はスマートコンストラクタ `Create` だけに限定し、`Result<T, ValidationError>` を返す。コンストラクタは `private`。
- 制約付きの単純型は `sealed record`（クラス）にし、プロパティは `{ get; }` のみにする。
  - **位置指定レコードにしない**：public コンストラクタと `init` が公開され、`with` 式で検証をすり抜けられる。
  - **`record struct` にしない**：`default` で検証をすり抜けられる。
- 例外：外部から来たままの値を表す `Unvalidated*` 型と DTO だけはプリミティブ（`string?` など）を使ってよい。
- 検証済みの部品だけでできている複合型（`CustomerInfo`、`Address` など）は位置指定レコードでよい。

### 2. 選択肢は union 型で表す
- 「AまたはB」は `public union X(A, B);` で宣言する。bool フラグ、null 許容フィールドの組み合わせ、種別コード文字列で表さない。
- union を扱う `switch` には `_` / `default` / `var` の腕を書かない。ケースを追加したときにコンパイラが漏れを指摘できなくなる。
- union は struct で、default 値は中身が null になる。中身の null は `null =>` の腕で受ける（通常は `throw new UnreachableException()`）。
- 自分で設計する継承階層は `closed` にして網羅性を効かせる。
- 詳細は `references/union-types.md`。

### 3. 不正な状態を表現不可能にする
- 業務ルール（「メールか住所の少なくとも一方は必須」など）は、検証コードより先に型で表現できないか検討する。
- 空であってはならない集合は `NonEmptyList<T>` のような型にする。

### 4. ライフサイクルの状態ごとに別の型にする
- `Order` に `Status` プロパティを持たせるのではなく、`UnvalidatedOrder` → `ValidatedOrder` → `PricedOrder` のように状態ごとに型を分ける。
- 状態遷移は「前の状態の型 → 次の状態の型」の関数にする。途中の状態の型は `internal` にしてよい。

### 5. ワークフローは関数のパイプライン
- ワークフローは「コマンド → `Task<Result<IReadOnlyList<イベント>, エラー>>`」の delegate として定義する。
- 各ステップ（Validate, Price, Acknowledge…）は小さな関数にして合成する。
- Result の合成は LINQ のクエリ構文（`from ... in ... select`）で書く。クエリ式の中では `await` できないので、非同期の処理は先に実行して結果を変数に入れておく。
- 出力イベントやエラーも union 型にする（`public union PlaceOrderError(ValidationError, PricingError);`）。
- ワークフローは「読み込み → 判断 → 保存」までを行う（ルール7）。ワークフローを呼べば保存まで終わっていて、呼び出し側が保存を忘れられない形にする。

### 6. エラーは Result で返す
- ドメインのエラー（検証失敗、業務ルール違反）は例外にせず `Result` を返す。
- 例外は、インフラ障害と回復不能なプログラミングエラー（`UnreachableException` など）だけに使う。
- Result 型がなければ、お手本の `Common/Result.cs` と同じ形で共有カーネルに定義する。

### 7. 副作用は端に寄せる（I/O は依存の delegate を通す）
- ドメインのコードは I/O を直接行わない。DB、HTTP、ファイル、現在時刻（`DateTime.Now`）、乱数、`Guid.NewGuid`、ロガーをドメインから直接使わない。
- 依存は名前付きの delegate 型で定義して引数で渡す（`CheckProductCodeExists`、`GetProductPrice`、`SavePlacedOrder` など）。`Func<...>` は使わない（DI に登録したときに型がぶつかるため）。
- **ワークフローは「読み込み → 判断 → 保存」までを行う。** 読み込みも保存（書き込み）も依存の delegate にして、ワークフローの一番外側の関数から呼ぶ。検証・計算・状態遷移などの判断は I/O を含まない純粋関数に分け、単体でテストできるようにする。
- 保存の依存は「状態と、他のコンテキストに知らせるイベントを、まとめて保存する」delegate にする（`delegate Task SavePlacedOrder(PendingStockOrder order, IReadOnlyList<PlaceOrderEvent> events)` など）。全部保存されるか何も保存されないかは、その実装（Infrastructure の `DbContext.SaveChanges` とアウトボックス）が保証する。保存できる状態は型で絞る（引き当て待ちの注文だけ、など）。
- **トランザクションの後に行いたいこと（メール送信など外部への副作用）は、別のワークフローに分ける。** 保存と一緒にイベントをアウトボックスに記録し、コミットの後にそのイベントで動く小さなワークフローで行う（お手本の `AcknowledgeOrder`。本の「長く続くワークフローは、外の世界を待つところで分ける」に当たる）。同じワークフローの中で保存の後に続けて呼ぶと、呼ばれ方によってはコミットの前に実行され、失敗しても送り直されない。
- 外部への副作用を含むワークフローはトランザクションで包まない。2回目の実行は、業務の記録（送ったかどうか）で防ぐ。送信と記録の間で落ちれば2回送られうるので、必要なら送信サービスの冪等キーを使う。
- **Infrastructure にアプリケーションの振る舞いを書かない。** Infrastructure に書くのは、依存の delegate に合うメソッドの実装（どう読み書きするか）、DTO と腐敗防止層の変換、技術的な処理（トランザクション、重複配信の除外、アウトボックスの配信）、DI の登録とエンドポイントだけ。何を読み、何を判断し、何をいつ保存するかは Domain に書く。
- **合成ルートは .NET の DI で組み立てる。** インフラの実装（`DbContext` や `HttpClient` を使うクラス）は DI に登録し、ファクトリでそれらを解決してワークフローの delegate に組み立て、delegate 型として登録する。エンドポイントやハンドラーは delegate を `[FromServices]` で受け取る。
- ドメイン層に `IServiceProvider`、`IServiceCollection`、コンストラクタ注入のサービスクラスを持ち込まない。DI の登録コードは各コンテキストの Infrastructure 層（`<Context>Module.cs` と `<Workflow>CompositionRoot.cs`）に置く。
- テストではコンテナを使わず、`Workflow.Create` にラムダを渡して組み立てる。
- 詳細とライフタイムの決め方は `references/composition-root.md`。

### 8. 境界では DTO を使う
- API・DB・メッセージのシリアライズにはドメイン型を使わず DTO を使う。
- DTO → ドメイン型は検証付きの変換、ドメイン型 → DTO は常に成功する変換にする。変換コードは Infrastructure 層に置く。

### 9. ユビキタス言語
- 型名・関数名・イベント名はドメインエキスパートの用語に合わせる。`Manager`、`Helper`、`Data`、`Info`、`Processor` など技術的な名前をドメインに持ち込まない。
- 新しい用語が出たら `docs/glossary.md` への追記を提案する。

### 10. 不変性
- ドメイン型はすべて不変にする。setter、`List<T>` の公開、ミュータブルなフィールドを使わない。コレクションは `IReadOnlyList<T>` や `ImmutableArray<T>` で公開する。

### 11. ワークフローにするかどうか
- 判断は「その処理にどれだけ業務ルールがあるか」で決める。コマンドかクエリかは出発点（初期値）であって、結論ではない。
- **コマンド（状態を変える処理）は、原則ワークフローにする。** 権限の確認、周辺のデータから見て実行してよいかの判定、実行後に知らせること（イベント）が、ほとんどのコマンドにあるため。ルールが少なければ、ステップの少ない小さなワークフローでよい。ワークフローにしないのは、本当にルールが何もない場合だけ。
- **クエリ（読み取り）でも、ルールがあればワークフローにする。** 入力の検証が必要（検索条件の制約など）、業務上の計算や判定がある（見積もり、料金計算、資格の判定など）、失敗のしかたが複数あり呼び出し側に区別して返したい、複数のステップを順に行う、のどれかがあればワークフローにする。出力はイベントではなく読み取りの結果にする。「クエリだからワークフローにしない」という判断はしない。
- **「見てよいものを絞り込んで返すだけ」のクエリは薄く作ってよい。** 読み込みの delegate を受け取る小さな関数として Domain に置く（ワークフローのように PublicTypes / Implementation にファイルを分けなくてよい。お手本の `Catalog.Domain/Queries/ProductQueries.cs`）。クエリの型も delegate にし、ワークフローと同じく DI で組み立てる。何を返すかもアプリケーションの振る舞いなので、Infrastructure には書かない。Infrastructure に書くのは読み込みの実装と DTO への変換だけ。権限や公開範囲の判定は必ずドメインのポリシー（純粋関数）を通し、操作している人（Actor）を必ず受け取る。ポリシーを通さずにデータを返す入口を作らない。
- 権限は二つに分ける。「どのロールがこの API を呼べるか」のような粗い判定は入口（エンドポイント）でよい。「所有者だけ」「この状態のときだけ」のような業務上の権限は、操作している人をコマンドやクエリの入力に含め、ワークフローやポリシーで判定する。
- 実行後のフック処理（通知、別のデータの更新など）は、ワークフローの中で直接呼ばず、ワークフローが返すイベントを受けて行う。
- 薄く作ったクエリにルールが増えてきたら、その時点でワークフローに格上げする。
- 詳細は `references/workflow-or-not.md`。

### 12. ワークフローやコンテキストをまたぐ依存
- ワークフローから別のワークフローを呼ばない。共通の処理は `Common` の純粋関数に、共通の型は `Common` に切り出す。
- 別のコンテキストの内部（Domain、Infrastructure、テーブル）を直接使わない。参照してよいのは相手の Contracts だけ。
- 別のコンテキストのものが必要なら、使う側が必要なものだけを自分の言葉でdelegate 型として宣言し、自分の Infrastructure 層の腐敗防止層（アダプター）で相手の Contracts につなぐ。
- 処理の結果を別のコンテキストに知らせるときは、呼び出しではなくイベントを使う。
- コンテキストごとに似た型ができるのは意図的な重複。共有するのは本当に意味が同じ小さな型だけにする（共有カーネル）。
- 詳細は `references/cross-context.md`。

### 13. 共通化の運用（Common を肥大化させない）
- 共通化は2回目から。型や関数は最初は使うワークフローの中に置き、2つ目のワークフローで本当に必要になってから `Common` に移す。「いずれ使いそう」で先に移さない。
- `Common` の中は、ドメインの概念の名前（`Addressing`、`Pricing`、`CustomerIdentity` など）でファイルや静的クラスの関数を分ける。`Utils`、`Helpers`、`Misc`、`Extensions` のような何でも入る名前は付けない。
- 制約付きの型は寄せてよいが、処理（関数）の共通化は慎重にする。ワークフローごとに要件が分かれ始めたら、無理に共通化せずそれぞれのワークフローに戻す。
- 1つのワークフローでしか使われなくなったものは、そのワークフローに戻す。
- `Common` のファイルが大きくなった（目安 300 行）ら、概念ごとの分割を提案する。特定の概念ばかり増え続けるなら、その概念を別のコンテキストに切り出すことを提案する。
- コンテキストをまたぐ共有カーネルは、意味が完全に同じ小さな型だけにする。
- 詳細は `references/cross-context.md` の「Common を肥大化させない」。

### 14. プロジェクト構成と依存の向き
- 境界づけられたコンテキストごとに `X.Contracts`、`X.Domain`、`X.Infrastructure` の3つのプロジェクトを作り、Host は各コンテキストの入口を呼ぶだけにする。
- どのコンテキストも層の役割は同じにする。アプリケーションの振る舞い（ワークフロー、薄いクエリ、ポリシー）は Domain、依存の実装・腐敗防止層・DTO の変換・技術的な処理・DI の登録・エンドポイントは Infrastructure、他のコンテキストへの公開は Contracts（ルール7）。ワークフローのないコンテキストでも、薄いクエリとポリシーは Domain に置き、構成は変えない。
- 依存の向き：Domain は SharedKernel だけに、Contracts はどこにも依存しない。Infrastructure は自分の Domain と Contracts、他のコンテキストの Contracts、SharedKernel、Messaging だけに依存する。Host は各コンテキストの Infrastructure と Messaging だけに依存する。
- 依存の向きはアーキテクチャテストで検査する。新しいコンテキストを足したら、テストにも足す。
- 小規模なら1プロジェクトの中のフォルダーと名前空間（`X.Domain` など）で分けてもよいが、名前と依存の向きは同じにそろえる。
- 詳細は `references/project-structure.md`。

### 15. ドメインをまたぐ更新
- 1つのトランザクションで更新するのは1つのコンテキストだけにする。他のコンテキストの状態を変えたいときは、ワークフローが返すイベントで伝え、受け取った側が自分のワークフローで更新する（結果整合）。
- イベントは、状態の保存と同じトランザクションでアウトボックスに記録し、コミット後に配信する。保存とイベントの送信を別々に行わない（片方だけ成功するのを防ぐ）。
- イベントは少なくとも1回届く（重複がありうる）。受け取る側は、処理済みのメッセージ ID を自分の状態と同じトランザクションで記録し、冪等にする。
- イベントを受け取るハンドラー（Infrastructure）がするのは、腐敗防止層で変換する・`Inbox.ReceiveOnceAsync` で重複を除く・ワークフローを呼ぶ、だけ。ハンドラーはメッセージごとの DI スコープで作られるので、ワークフローの依存（Scoped の `DbContext` に当たるもの）と同じスコープを使い、処理済みの記録と保存が1回の `SaveChanges` に入る。
- ワークフローが返したドメインのエラーは、もう一度配信しても結果が変わらないので、処理済みにして記録だけ残す。例外（インフラの障害）だけが何も反映されずに終わり、もう一度配信される。
- 待っている間の状態（在庫の引き当て待ちなど）は、業務上の正式な状態としてドメインの型で表す（ルール4）。相手から届いた業務上の失敗（在庫不足など）は、エラーではなくイベントとして扱う。
- 受け取ったイベントは、受け取る側の Infrastructure の腐敗防止層で自分の言葉に変換してからワークフローに渡す（ルール12）。公開するイベントは Contracts に置く。
- 同じ DB で、どうしても同時に更新しなければ業務が成り立たない場合だけ、プロセス層で1つのトランザクション（`BeginTransaction` や `TransactionScope`）を始め、その中で複数のコンテキストのワークフローを順に呼んでよい。例外として扱い、理由をコメントに書く。
- DB やサービスが分かれている場合は、サガ（失敗したら前の手順を取り消すイベント）で整合させる。取り消しの流れも状態とイベントとして設計する。
- 2つのコンテキストをいつも同時に更新したくなるなら、境界の引き方を見直す。
- 詳細は `references/cross-context-updates.md`。

## プロジェクト設定

ビルド設定・禁止 API・アーキテクチャテストが未導入なら、`references/project-setup.md` の内容の追加を提案する。

## 編集時の簡易チェック

このプラグインは `.cs` ファイルの編集後に grep ベースの簡易チェックを行い、違反の疑いを伝えてくる。本当に違反なら直す。誤検出（string への switch の `_` など）で、その行に正当な理由がある場合は、行末に `// sstack-ignore: 理由` と書いて対象外にしてよい。理由のない `sstack-ignore` は書かない。

- **フックが動かない環境（Hermes Agent など）では**：ドメイン層のファイルを書いたら、このスキルのフォルダーから見て `../../hooks/scripts/check-sstack-csharp.sh` にあるスクリプトを、ファイルごとに手で流す：`printf '{"tool_input":{"file_path":"%s"}}' "<絶対パス>" | bash <このスキルのフォルダー>/../../hooks/scripts/check-sstack-csharp.sh`。何も出力しなければ問題なし、`"decision": "block"` の JSON が出たら、その `reason` が指摘。
