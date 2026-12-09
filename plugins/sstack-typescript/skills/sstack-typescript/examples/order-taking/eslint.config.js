// ルールを lint で強制する設定（references/project-setup.md）。
// 型情報を使うルール（switch の網羅性など）があるので、typescript-eslint の projectService を有効にしている。
import js from "@eslint/js";
import functional from "eslint-plugin-functional";
import tseslint from "typescript-eslint";

// ドメインで使ってはいけない書き方（ルール1・6・7）
const domainRestrictedSyntax = [
  {
    // ルール1: ブランド型を偽造しない。as は simple-types.ts の create の中だけ（as const は可）
    selector: "TSAsExpression:not([typeAnnotation.typeName.name='const'])",
    message: "ドメインで as によるキャストをしない。制約付きの型は simple-types.ts の create で作る（ルール1）",
  },
  {
    selector: "TSNonNullExpression",
    message: "ドメインで ! による non-null の断言をしない。undefined の場合を型で扱う（ルール3）",
  },
  {
    selector: "NewExpression[callee.name='Date'], MemberExpression[object.name='Date'][property.name='now']",
    message: "ドメインで現在時刻を直接取得しない。値か関数を引数で渡す（ルール7）",
  },
  {
    selector:
      "MemberExpression[object.name='Math'][property.name='random'], MemberExpression[object.name='crypto']",
    message: "ドメインで乱数や ID を直接生成しない。関数を引数で渡す（ルール7）",
  },
  {
    selector:
      "MemberExpression[object.name='console'], CallExpression[callee.name='fetch'], MemberExpression[object.name='process']",
    message: "ドメインで I/O（コンソール、通信、環境変数）を使わない。依存は関数として引数で渡す（ルール7）",
  },
];

export default tseslint.config(
  { ignores: ["node_modules/", "eslint.config.js", ".dependency-cruiser.cjs"] },
  js.configs.recommended,
  ...tseslint.configs.recommendedTypeChecked,
  {
    languageOptions: { parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname } },
    rules: {
      // ルール2: ユニオン型の switch はケースを列挙し、default を書かない
      //（default があるとケースを足したときに漏れを検出できない。string や number の switch では default が必要）
      "@typescript-eslint/switch-exhaustiveness-check": [
        "error",
        {
          allowDefaultCaseForExhaustiveSwitch: false,
          considerDefaultExhaustiveForUnions: false,
          requireDefaultForNonUnion: true,
        },
      ],
      "@typescript-eslint/consistent-type-definitions": ["error", "type"],
      "@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_" }],
    },
  },
  {
    // ドメイン層と共有カーネルだけに適用するルール（ルール1・3・6・7・10）
    files: ["src/*/domain/**/*.ts", "src/shared-kernel/**/*.ts"],
    plugins: { functional },
    rules: {
      "no-restricted-syntax": ["error", ...domainRestrictedSyntax],
      "no-restricted-imports": [
        "error",
        {
          patterns: [
            {
              regex: "^(node:|zod$|hono|@hono/)",
              message: "ドメインはフレームワークや I/O に依存しない（ルール7・14）",
            },
          ],
        },
      ],
      // ルール6: ドメインのエラーは Result で返す
      "functional/no-throw-statements": "error",
      "functional/no-try-statements": "error",
      "functional/no-promise-reject": "error",
      // ルール10: 不変性と関数中心
      "functional/no-let": "error",
      "functional/immutable-data": "error",
      "functional/no-loop-statements": "error",
      "functional/no-classes": "error",
      "functional/no-this-expressions": "error",
    },
  },
  {
    // ブランド型を作る（as でキャストする）のは simple-types.ts の中だけ
    files: ["src/*/domain/**/simple-types.ts"],
    rules: {
      "no-restricted-syntax": ["error", ...domainRestrictedSyntax.slice(1)],
    },
  },
  {
    files: ["tests/**/*.ts"],
    rules: {
      "@typescript-eslint/no-unsafe-assignment": "off",
      "@typescript-eslint/no-unsafe-member-access": "off",
    },
  },
);
