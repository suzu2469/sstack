# dmmf-skills

Scott Wlaschin『Domain Modeling Made Functional』の流儀を、コーディングエージェント（Claude Code、Hermes Agent）に守らせるためのプラグイン集です。

| プラグイン | 対象 | 中身 |
|---|---|---|
| [`dmmf-csharp`](plugins/dmmf-csharp) | C# 15（.NET 11、union 型） | ルールのスキル、`/dmmf-design`、`/dmmf-review`、`dmmf-reviewer` エージェント、`.cs` 編集後の簡易チェック |
| [`dmmf-fsharp`](plugins/dmmf-fsharp) | F#（FsToolkit.ErrorHandling） | ルールのスキル、`/dmmf-fs-design`、`/dmmf-fs-review`、`dmmf-fs-reviewer` エージェント、`.fs` 編集後の簡易チェック |
| [`dmmf-typescript`](plugins/dmmf-typescript) | TypeScript（ブランド型、自前の Result、ESLint、dependency-cruiser） | ルールのスキル、`/dmmf-ts-design`、`/dmmf-ts-review`、`dmmf-ts-reviewer` エージェント、`.ts` 編集後の簡易チェック |

どれも、本の「注文を受け付ける（PlaceOrder）」ワークフローを書いたお手本コードを、ワークフローの文書と形式仕様（Quint）つきで同梱しています。

## 設計の流れ（全言語共通）

1. 型や実装より先に、ワークフローの文書（`docs/workflows/<名前>.md`）と Quint の形式仕様（`docs/workflows/<名前>.qnt`）を書き、`quint test` と `quint run` で検査する
2. 仕様と文書を開発者に見せて、合意を取る。開発者に確認するのはこの1回だけ
3. 合意の後は確認を求めず、型・実装・テストを最後まで書き、チェックを通してから報告する。途中で仕様と合わないことが分かったら、仕様と文書を直して検査を通し直し、報告に書く

形式仕様の検査には Node.js が要ります（`npx @informalsystems/quint@0.35.0`。インストールは不要）。書き方は各プラグインの `references/formal-spec.md` にあります。

## インストール（Claude Code）

```
/plugin marketplace add suzu2469/dmmf-skills
/plugin install dmmf-csharp@dmmf-skills
/plugin install dmmf-fsharp@dmmf-skills
/plugin install dmmf-typescript@dmmf-skills
```

使う言語のものだけ入れれば大丈夫です。private リポジトリなので、GitHub にアクセスできる環境（`gh auth login` 済みなど）で実行してください。

## インストール（Hermes Agent）

clone して、`plugins/` を Hermes のスキルの置き場所に足します。Hermes は下の階層の `SKILL.md` まで探すので、3つのプラグインのスキルがまとめて入ります。

```yaml
# ~/.hermes/config.yaml
skills:
  external_dirs:
    - <clone した場所>/plugins
```

更新は `git pull` だけです。`~/.hermes/skills/` に同じ名前のスキルが残っていると、そちらが優先されるので消してください。

Claude Code との違い:

- レビュー用エージェントは自動では登録されません。レビュー用スキルは、`agents/` の写し（`references/reviewer-agent.md`）をサブエージェント（`delegate_task`）に渡します。
- 編集時の簡易チェック（フック）は動きません。各スキルの「編集時の簡易チェック」に書いた手順で、スクリプトを手で流します。
- Hermes のスキル一覧に出るのは、description の1行目の短い説明（56文字まで）です。

`agents/*-reviewer.md` を直したら、`scripts/hermes-compat.sh` を実行して写しをそろえてください。CI が写しのずれと description の長さを検査します。

お手本の文書や形式仕様（`examples/order-taking/docs/workflows/`）を直したら、3つのお手本を同じ内容にそろえ、`scripts/check-specs.sh` を実行してください。CI も同じ検査（3つが同じか、各仕様の見出しに書いた `quint` のコマンドが通るか）をします。

## ルール（全言語共通）

1. プリミティブを裸で使わない（制約付きの単純型 + スマートコンストラクタ）
2. 選択肢は union / 判別共用体で表し、ワイルドカードで網羅性を潰さない
3. 不正な状態を表現不可能にする
4. ライフサイクルの状態ごとに別の型にする
5. ワークフローは関数のパイプライン
6. ドメインのエラーは Result で返す
7. 副作用は端に寄せる（I/O は依存の関数で渡す）。ワークフローは読み込み → 判断 → 保存までを行い、infrastructure にアプリケーションの振る舞いを書かない
8. 境界では DTO を使う
9. ユビキタス言語
10. 不変性
11. ワークフローにするかは業務ルールの量で決める。コマンドは原則ワークフロー、クエリもルールがあればワークフロー。見てよいものを絞り込むだけのクエリは domain の小さな関数として薄く作るが、権限・公開範囲のポリシーは必ず通す
12. ワークフローから別のワークフローを呼ばず、別のコンテキストは使う側が宣言した依存と腐敗防止層でつなぐ
13. 共通化は2回目から。Common は概念の名前で分け、肥大化したら分割やコンテキストの切り出しを検討する
14. コンテキストごとに Contracts / Domain / Infrastructure の3層をそろえ、依存の向きをアーキテクチャテストで守る
15. 1つのトランザクションで更新するのは1つのコンテキストだけ。他のコンテキストへはイベントとアウトボックスで伝え、受け取る側は冪等にする

詳細は各プラグインのスキル（`skills/*/SKILL.md`）を参照してください。
