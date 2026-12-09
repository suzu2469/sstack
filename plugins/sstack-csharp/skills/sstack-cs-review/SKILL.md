---
name: sstack-cs-review
description: >
  Use to review C# domain code for sstack rule violations.
  This skill should be used when the user asks to review C# domain code against the sstack rules
  (built on Domain Modeling Made Functional), e.g. "/sstack-cs-review", "sstack でレビューして", "DMMF でレビューして", "ドメインのコードをレビュー",
  "ルール違反がないかチェック", "review this against sstack". It runs the sstack-cs-reviewer agent on the
  changed or specified files and helps fix the findings.
argument-hint: "[ファイルやフォルダー（省略時は未コミットの変更）]"
metadata:
  version: "0.2.0"
---

# sstack レビュー（/sstack-cs-review）

レビュー対象の指定: $ARGUMENTS

## 手順

1. **対象ファイルを決める。**
   - 引数でファイルやフォルダーが指定されていれば、その中の `*.cs` を対象にする。
   - 指定がなければ、git の未コミットの変更（`git diff --name-only HEAD` と `git ls-files --others --exclude-standard`）から `*.cs` を対象にする。変更がなければ、直近のコミット（`git diff --name-only HEAD~1`）を対象にする。
   - 対象がなければ、その旨を伝えて終わる。

2. **レビュー用エージェントに任せる。** `sstack-cs-reviewer` エージェントを起動し、対象ファイルの一覧と、ドメイン層のプロジェクト（名前に `Domain` を含むプロジェクトなど）がどれかを渡す。実装した本人の視点を持ち込まないよう、自分では判定せずエージェントの結果を使う。
   - **エージェントを起動できない環境（Hermes Agent など）では**：同じ定義の写しが `references/reviewer-agent.md` にある。サブエージェント（Hermes では `delegate_task`）を起動し、その本文（frontmatter より後ろ）を context にそのまま入れ、対象ファイルの一覧（絶対パス）とドメイン層の場所を渡す。サブエージェントにはファイルを変更させない。

3. **結果を報告する。** エージェントの指摘を、重大度（違反 → 要検討）の順に、ルール番号・ファイルと行・修正案を添えて短く伝える。違反がなければそう伝える。

4. **修正する。** ユーザーが望めば（または作業の流れで修正まで頼まれていれば）、`sstack-csharp` スキルのルールに従って違反を直し、`dotnet build` と `dotnet test` が使えれば実行して確認する。「要検討」の指摘は設計判断なので、レビューだけを頼まれたときは、直す前にユーザーに確認する。設計スキル（`/sstack-cs-design`）の合意の後の流れで呼ばれたときは確認しない。合意した仕様と文書の範囲で直せるものは直し、仕様を変える必要があるものは直さずに、報告の「提案」に書く。
