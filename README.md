# sstack

sstack は、Scott Wlaschin『Domain Modeling Made Functional』のエッセンスを取り込んだ独自のスキル集です。型より先にワークフローの文書と Quint の形式仕様を書いて開発者と1回だけ合意し、その後は確認を求めずに実装を最後まで書く、という流れと、ドメインのコードの書き方のルールを、コーディングエージェント（Claude Code、Hermes Agent）に守らせます。

本の考え方（制約付きの型、選択肢を表す型、Result、ワークフローのパイプライン、純粋な中心と端の I/O）を土台にしていますが、ルールの範囲や設計の進め方は本から離れて独自に決めています（形式仕様での合意、コンテキストごとの3層、アウトボックスなど）。

| プラグイン | 対象 | 中身 |
|---|---|---|
| [`sstack-csharp`](plugins/sstack-csharp) | C# 15（.NET 11、union 型） | ルールのスキル、`/sstack-cs-design`、`/sstack-cs-review`、`sstack-cs-reviewer` エージェント、`.cs` 編集後の簡易チェック |
| [`sstack-fsharp`](plugins/sstack-fsharp) | F#（FsToolkit.ErrorHandling） | ルールのスキル、`/sstack-fs-design`、`/sstack-fs-review`、`sstack-fs-reviewer` エージェント、`.fs` 編集後の簡易チェック |
| [`sstack-typescript`](plugins/sstack-typescript) | TypeScript（ブランド型、自前の Result、ESLint、dependency-cruiser） | ルールのスキル、`/sstack-ts-design`、`/sstack-ts-review`、`sstack-ts-reviewer` エージェント、`.ts` 編集後の簡易チェック |

どれも、本の「注文を受け付ける（PlaceOrder）」ワークフローを書いたお手本コードを、ワークフローの文書と形式仕様（Quint）つきで同梱しています。

## 設計の流れ（全言語共通）

1. 型や実装より先に、ワークフローの文書（`docs/workflows/<名前>.md`）と Quint の形式仕様（`docs/workflows/<名前>.qnt`）を書き、`quint test` と `quint run` で検査する
2. 仕様と文書を開発者に見せて、合意を取る。開発者に確認するのはこの1回だけ
3. 合意の後は確認を求めず、型・実装・テストを最後まで書き、チェックを通してから報告する。途中で仕様と合わないことが分かったら、仕様と文書を直して検査を通し直し、報告に書く

形式仕様の検査には Node.js が要ります（`npx @informalsystems/quint@0.35.0`。インストールは不要）。書き方は各プラグインの `references/formal-spec.md` にあります。

## 作業全体の決まり（全言語共通）

スキルを使って作業するエージェントは、次の3つも守ります。詳しくは各プラグインのルールのスキルの「作業全体の決まり」にあります。

- 作業の進め方は pstack に従う。sstack の手順やルールと食い違うときは、sstack を優先する。
- 文書を書く前に、コード・テスト・lint に置き換えられないか考える。ワークフローの文書は合意に使うので残す。
- 変更の Why は、プロジェクトの `docs/adr/` に ADR として残す。

## 旧名（dmmf-skills）からの移行

リポジトリとスキルの名前を、dmmf-skills から sstack に変えました。本の流儀をそのまま守らせるものではなく、本のエッセンスを取り込んだ独自のスキル集になったためです。

| 旧名 | 新しい名前 |
|---|---|
| リポジトリ `suzu2469/dmmf-skills` | `suzu2469/sstack`（GitHub が旧名からの転送を続けます） |
| マーケットプレイス `dmmf-skills` | `sstack` |
| プラグイン・ルールのスキル `dmmf-typescript` / `dmmf-fsharp` / `dmmf-csharp` | `sstack-typescript` / `sstack-fsharp` / `sstack-csharp` |
| `/dmmf-ts-design`、`/dmmf-fs-design`、`/dmmf-design` | `/sstack-ts-design`、`/sstack-fs-design`、`/sstack-cs-design` |
| `/dmmf-ts-review`、`/dmmf-fs-review`、`/dmmf-review` | `/sstack-ts-review`、`/sstack-fs-review`、`/sstack-cs-review` |
| エージェント `dmmf-ts-reviewer`、`dmmf-fs-reviewer`、`dmmf-reviewer` | `sstack-ts-reviewer`、`sstack-fs-reviewer`、`sstack-cs-reviewer` |
| フックの環境変数 `DMMF_*`、行末の `dmmf-ignore` | `SSTACK_*`、`sstack-ignore`（旧名もそのまま使えます） |

- Claude Code: `/plugin marketplace remove dmmf-skills` で古いマーケットプレイスを外してから、下のインストールの手順で入れ直します。
- Hermes Agent: clone の場所を変えたら（ghq なら `~/go/src/github.com/suzu2469/sstack`）、`skills.external_dirs` も合わせて直します。clone のリモートは `git remote set-url origin https://github.com/suzu2469/sstack.git` で新しい名前にします。
- プロジェクトの `CLAUDE.md` や `AGENTS.md` に旧名のスキルやコマンドを書いていたら、新しい名前に直します。

## インストール（Claude Code）

```
/plugin marketplace add suzu2469/sstack
/plugin install sstack-csharp@sstack
/plugin install sstack-fsharp@sstack
/plugin install sstack-typescript@sstack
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
