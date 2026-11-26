# プロジェクト設定

ルールをコンパイラ・lint・テストで強制するための設定。プロジェクトに未導入なら追加を提案する。
実物は `examples/order-taking/`（`tsconfig.json`、`eslint.config.js`、`.dependency-cruiser.cjs`、`package.json`）。

## パッケージ

```sh
npm install -D typescript@~6.0 typescript-eslint eslint @eslint/js eslint-plugin-functional dependency-cruiser vitest fast-check
```

- TypeScript を 6.0 系にしているのは、typescript-eslint が TypeScript 7 にまだ対応していないため（作成時点）。対応したら上げる。
- バージョンは導入時に最新を確認する。

## tsconfig.json

```jsonc
{
  "compilerOptions": {
    "strict": true,
    "noUncheckedIndexedAccess": true,       // 配列やインデックスの読み取りを T | undefined にする
    "exactOptionalPropertyTypes": true,     // x?: T に undefined を代入させない
    "noImplicitReturns": true,              // switch の網羅漏れ（戻り値がない経路）をエラーにする
    "noFallthroughCasesInSwitch": true,
    "noPropertyAccessFromIndexSignature": true,
    "noUnusedLocals": true,
    "noUnusedParameters": true,
    "verbatimModuleSyntax": true            // 型だけの import に import type を強制する
  }
}
```

## ESLint（eslint.config.js）

型情報を使うルールがあるので、`parserOptions.projectService: true` を設定する。

| 対象 | ルール | 強制するもの |
|---|---|---|
| すべて | `@typescript-eslint/switch-exhaustiveness-check`（`allowDefaultCaseForExhaustiveSwitch: false`、`requireDefaultForNonUnion: true`） | ユニオン型の switch はケースを列挙し、default を書かない（ルール2） |
| すべて | `@typescript-eslint/consistent-type-definitions: ["error", "type"]` | interface ではなく type（ルール10） |
| domain | `no-restricted-syntax` | `as` キャスト（`as const` と `simple-types.ts` は除く）、`!`、`Date.now()` / `new Date()`、`Math.random()`、`crypto`、`console`、`fetch`、`process`（ルール1・3・7） |
| domain | `no-restricted-imports` | `node:*`、`zod`、`hono` などの import（ルール7・14） |
| domain | `functional/no-throw-statements`、`no-try-statements`、`no-promise-reject` | 例外を使わない（ルール6） |
| domain | `functional/no-let`、`immutable-data`、`no-loop-statements`、`no-classes`、`no-this-expressions` | 不変性と関数中心（ルール10） |

domain の判定は `files: ["src/*/domain/**/*.ts"]` で行う。フォルダー構成が違う場合は合わせて変える。

## dependency-cruiser（.dependency-cruiser.cjs）

依存の向き（ルール7・12・14）を検査する。お手本の設定には次の規則がある。

| 規則 | 内容 |
|---|---|
| `domain-no-packages` | domain は npm パッケージや Node の組み込みモジュールに依存しない |
| `domain-only-own-domain-and-lib` | domain は自分の domain と `src/lib`、`src/shared-kernel` だけに依存する |
| `domain-common-not-workflows` | `domain/common` は個々のワークフローに依存しない |
| `workflow-internals-private`、`...-across-workflows` | ワークフローの `internal-types.ts` と `implementation.ts` をフォルダーの外から import しない |
| `shared-kernel-only-lib` | `src/lib` と `src/shared-kernel` は `src/lib` だけに依存する |
| `messaging-no-contexts` | `src/messaging` はどのコンテキストにも依存しない |
| `contracts-depend-on-nothing` | contracts は自分の contracts と `src/lib` だけに依存する |
| `infrastructure-only-other-contracts` | infrastructure が使ってよい他のコンテキストのものは contracts だけ |
| `host-only-infrastructure` | host は各コンテキストの infrastructure と `src/messaging` だけを使う |
| `no-circular`、`not-to-unresolvable` | 循環参照と、解決できない import |

`npm run lint:deps`（`depcruise src --config .dependency-cruiser.cjs`）で実行する。
テストからも実行し、`npm test` だけで違反に気づけるようにする（`tests/architecture.test.ts`）。

```ts
import { cruise } from "dependency-cruiser";
import extractDepcruiseOptions from "dependency-cruiser/config-utl/extract-depcruise-options";

it("依存の向きのルールに違反していない", async () => {
  const options = await extractDepcruiseOptions("./.dependency-cruiser.cjs");
  const { output } = await cruise(["src"], { ...options, validate: true, outputType: "json" });
  const result = typeof output === "string" ? JSON.parse(output) : output;
  expect(result.summary.violations.map((v) => `${v.rule.name}: ${v.from} → ${v.to}`)).toEqual([]);
});
```

## まとめて実行する

```json
"scripts": {
  "typecheck": "tsc --noEmit",
  "lint": "eslint .",
  "lint:deps": "depcruise src --config .dependency-cruiser.cjs",
  "test": "vitest run",
  "check": "npm run typecheck && npm run lint && npm run lint:deps && npm test"
}
```

作業の最後と CI で `npm run check` を実行する。
