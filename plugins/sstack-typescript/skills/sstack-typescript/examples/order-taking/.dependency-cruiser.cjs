// 依存の向きの検査（ルール7・12・14・15）。`npm run lint:deps` と tests/architecture.test.ts で使う。
//
//   lib、shared-kernel    → lib だけ（業務の概念を持たない純粋なライブラリと、意味が完全に同じ小さな型）
//   messaging             → lib と npm パッケージだけ（アウトボックスと配信の技術的な部品）
//   <ctx>/domain          → 自分の domain と lib、shared-kernel だけ（フレームワーク、I/O、messaging にも依存しない）
//   <ctx>/contracts       → 自分の contracts と lib だけ
//   <ctx>/infrastructure  → 自分の domain と contracts、他のコンテキストの contracts、lib、shared-kernel、messaging、npm パッケージ
//   host                  → 各コンテキストの infrastructure と messaging だけ
//
// 新しいコンテキストを足しても、フォルダー名が <ctx>/(contracts|domain|infrastructure) なら自動で対象になる。

/** @type {import('dependency-cruiser').IConfiguration} */
module.exports = {
  forbidden: [
    {
      name: "domain-no-packages",
      comment: "domain は npm パッケージや Node の組み込みモジュールに依存しない（純粋な関数と型だけにする）",
      severity: "error",
      from: { path: "^src/[^/]+/domain/" },
      to: { dependencyTypes: ["npm", "npm-dev", "npm-optional", "npm-peer", "npm-no-pkg", "npm-unknown", "core"] },
    },
    {
      name: "domain-only-own-domain-and-lib",
      comment: "domain は自分のコンテキストの domain と src/lib、src/shared-kernel だけに依存する（contracts、infrastructure、messaging、host、他のコンテキストは不可）",
      severity: "error",
      from: { path: "^src/([^/]+)/domain/" },
      to: { path: "^src/", pathNot: ["^src/$1/domain/", "^src/lib/", "^src/shared-kernel/"] },
    },
    {
      name: "domain-common-not-workflows",
      comment: "domain/common は個々のワークフローに依存しない（共通のものが特定のワークフローを知らないようにする）",
      severity: "error",
      from: { path: "^src/([^/]+)/domain/common/" },
      to: { path: "^src/[^/]+/domain/", pathNot: "^src/$1/domain/common/" },
    },
    {
      name: "workflow-internals-private",
      comment: "ワークフローの internal-types.ts と implementation.ts は、そのフォルダーの外から import しない（index.ts 経由にする）",
      severity: "error",
      from: { pathNot: "^src/[^/]+/domain/" },
      to: { path: "^src/[^/]+/domain/[^/]+/(internal-types|implementation)\\.ts$" },
    },
    {
      name: "workflow-internals-private-across-workflows",
      comment: "別のワークフローの internal-types.ts と implementation.ts を import しない（ワークフローから別のワークフローを呼ばない）",
      severity: "error",
      from: { path: "^(src/[^/]+/domain/[^/]+)/" },
      to: { path: "^src/[^/]+/domain/[^/]+/(internal-types|implementation)\\.ts$", pathNot: "^$1/" },
    },
    {
      name: "shared-kernel-only-lib",
      comment: "shared-kernel と lib は lib だけに依存する（どのコンテキストにも、npm パッケージにも依存しない）",
      severity: "error",
      from: { path: "^src/(lib|shared-kernel)/" },
      to: { pathNot: ["^src/lib/", "^src/shared-kernel/"] },
    },
    {
      name: "messaging-no-contexts",
      comment: "messaging は技術的な部品なので、どのコンテキストにも shared-kernel にも依存しない",
      severity: "error",
      from: { path: "^src/messaging/" },
      to: { path: "^src/", pathNot: ["^src/messaging/", "^src/lib/"] },
    },
    {
      name: "contracts-depend-on-nothing",
      comment: "contracts はどこにも依存しない（自分の contracts と src/lib だけ）。ドメイン型との変換は infrastructure に置く",
      severity: "error",
      from: { path: "^src/([^/]+)/contracts/" },
      to: { pathNot: ["^src/$1/contracts/", "^src/lib/"] },
    },
    {
      name: "infrastructure-only-other-contracts",
      comment: "infrastructure が使ってよい他のコンテキストのものは contracts だけ（腐敗防止層でつなぐ）",
      severity: "error",
      from: { path: "^src/([^/]+)/infrastructure/" },
      to: { path: "^src/", pathNot: ["^src/$1/", "^src/[^/]+/contracts/", "^src/lib/", "^src/shared-kernel/", "^src/messaging/"] },
    },
    {
      name: "host-only-infrastructure",
      comment: "host は各コンテキストの infrastructure（compose と mapEndpoints）と messaging だけを使う",
      severity: "error",
      from: { path: "^src/host/" },
      to: { path: "^src/[^/]+/(domain|contracts)/" },
    },
    {
      name: "no-circular",
      severity: "error",
      from: {},
      to: { circular: true },
    },
    {
      name: "not-to-unresolvable",
      severity: "error",
      from: {},
      to: { couldNotResolve: true },
    },
  ],
  options: {
    doNotFollow: { path: "node_modules" },
    tsPreCompilationDeps: true,
    tsConfig: { fileName: "tsconfig.json" },
    enhancedResolveOptions: {
      exportsFields: ["exports"],
      conditionNames: ["import", "require", "node", "default", "types"],
      extensions: [".ts", ".js", ".mjs", ".cjs", ".d.ts"],
    },
  },
};
