# レビューチェックリスト

番号は SKILL.md のルール番号。違反を見つけたら、ルール番号・ファイルと行・問題・修正案を添えて報告する。

## 1. プリミティブ
- [ ] ドメインの公開シグネチャ（プロパティ、引数、戻り値）に裸の `string` / `int` / `decimal` / `Guid` がない（`Unvalidated*` と DTO は除く）
- [ ] 制約付きの単純型が `sealed record` + private コンストラクタ + `{ get; }` + `Create` になっている
- [ ] 制約付きの単純型が位置指定レコードや `record struct` になっていない

## 2. union
- [ ] 「AまたはB」が union（または closed 階層）で表されている
- [ ] union を扱う switch に `_` / `default` / `var` の腕がない
- [ ] union の中身の null を `null =>` の腕で受けている
- [ ] union に足したメンバーが組み込みの `Value` と名前がぶつかっていない

## 3. 不正な状態
- [ ] 状態を表す bool / enum フラグや、null 許容フィールドの組み合わせがない
- [ ] 型で表現できる業務ルールを実行時の検証で済ませていない

## 4. 状態ごとの型
- [ ] ライフサイクルの状態ごとに型が分かれている（`Status` プロパティで切り替えていない）

## 5. パイプライン
- [ ] ワークフローが「入力 → Result<イベント, エラー>」の関数になっている
- [ ] ステップが小さな関数に分かれていて、Result が Bind / LINQ クエリ構文で合成されている
- [ ] イベントとエラーが union になっている

## 6. エラー
- [ ] ドメインのエラーで例外を投げていない（`UnreachableException` などプログラミングエラーは可）
- [ ] 設計段階の `NotImplementedException` が残っていない

## 7. 純粋なコア
- [ ] ドメイン層に DB・HTTP・ファイル・`DateTime.Now`・乱数・`Guid.NewGuid`・ロガー・DI コンテナの使用がない
- [ ] 依存が名前付きの delegate 型の引数で渡されている（`Func<...>` ではない）
- [ ] ドメイン層に `IServiceProvider`・`IServiceCollection`・`GetRequiredService`・コンストラクタ注入のサービスクラスがない
- [ ] 合成ルートで、DI から解決したインフラの実装を使ってワークフローの delegate を組み立て、delegate 型で登録している
- [ ] ワークフローの delegate のライフタイムが、依存の中で最も短いもの以下になっている（Singleton が Scoped を閉じ込めていない）
- [ ] EF Core の属性などインフラの都合がドメイン型に入っていない

## 8. DTO
- [ ] シリアライズに DTO が使われ、ドメイン型が API や DB に直接出ていない
- [ ] DTO ⇔ ドメイン型の変換が境界の層にある

## 9. ユビキタス言語
- [ ] 名前がドメインの用語に沿っていて、`Manager` / `Helper` / `Data` / `Info` / `Processor` などがない

## 10. 不変性
- [ ] すべてのドメイン型が不変（setter・公開された `List<T>`・ミュータブルなフィールドがない）
