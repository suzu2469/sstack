# TypeScript でつまずきやすい点

## ブランド型（ルール1）

TypeScript の型は構造で比べられるので、`type OrderId = string` と書いても `string` と区別されない。
ブランド型にすると、別の型として扱われる。

```ts
// src/lib/brand.ts
declare const brand: unique symbol;
export type Brand<T, Name extends string> = T & { readonly [brand]: Name };

// simple-types.ts（ConstrainedType と ValidationError は src/shared-kernel/validation.ts）
export type OrderId = Brand<string, "OrderId">;

export const OrderId = {
  value: (s: OrderId): string => s,
  create: (fieldName: string, input: string): Result<OrderId, ValidationError> =>
    ConstrainedType.createString(fieldName, (s) => s as OrderId, 50, input),
} as const;
```

- 型と定数に同じ名前を付けてよい（型の名前空間と値の名前空間が別なため）。`import { OrderId }` で両方が入る。型だけが必要なら `import type { OrderId }`。
- ブランド型は `string` の部分型なので、`OrderId` を `string` の引数に渡すことはできてしまう。逆（`string` → `OrderId`）はできない。取り出すときも `OrderId.value(id)` を使うと、意図が読み取りやすい。
- ブランド型の値を作る `as` は、`simple-types.ts` の `create` の中だけに書く。ほかの場所の `as` は lint（`no-restricted-syntax`）でエラーになる。テストで値が必要なときも `create` を使う。
- 制約のない包み（`HtmlString` など）にはキャストを使わず、`{ readonly kind: "HtmlString"; readonly html: string }` のようなタグ付きのオブジェクトにする。

## 判別共用体と網羅性（ルール2）

```ts
export type ProductCode =
  | { readonly kind: "Widget"; readonly code: WidgetCode }
  | { readonly kind: "Gizmo"; readonly code: GizmoCode };

const value = (productCode: ProductCode): string => {
  switch (productCode.kind) {
    case "Widget":
      return WidgetCode.value(productCode.code);
    case "Gizmo":
      return GizmoCode.value(productCode.code);
  }
};
```

- 戻り値の型を書き、`default` を書かない。ケースを足すと、`noImplicitReturns`（戻り値がない経路がある）と lint の `@typescript-eslint/switch-exhaustiveness-check` がエラーにする。
- 戻り値のない `switch`（副作用だけの場合）は型チェックでは漏れを検出できないので、lint の `switch-exhaustiveness-check` が頼り。lint を必ず実行する。
- 判別するフィールドの名前は `kind` にそろえる。
- 値を持たない選択肢だけなら、文字列リテラルのユニオン（`type SendResult = "Sent" | "NotSent"`）でよい。`switch` の書き方は同じ。
- TypeScript の `enum` は使わない。文字列リテラルのユニオンで足りる。

## Result の合成（ルール5・6）

```ts
const toCustomerInfo = (info: UnvalidatedCustomerInfo): Result<CustomerInfo, ValidationError> => {
  const firstName = String50.create("FirstName", info.firstName);
  if (!firstName.ok) return firstName;   // ここで firstName は失敗の型に絞り込まれるので、そのまま返せる
  const emailAddress = EmailAddress.create("EmailAddress", info.emailAddress);
  if (!emailAddress.ok) return emailAddress;

  return ok({ name: firstName.value, emailAddress: emailAddress.value });
};
```

- F# の `result { let! ... }` に当たるのが「失敗なら早期リターン」。少し長くなるが、型の絞り込みが効き、読みやすい。
- 配列は `traverse(items, f)`（最初のエラーで止まる）、エラーの型を変えるときは `mapError(f)(result)`。
- ステップのエラーをワークフローのエラーに包むときは、`if (!x.ok) return err({ kind: "Validation", error: x.error });` と書く。
- `async` の関数も、ドメインのエラーは `Promise<Result<...>>` で返す。`throw` や `Promise.reject` を使わない。
- Effect や neverthrow などのライブラリに置き換えてもよいが、そのときはお手本とルールの書き方もそろえて変える。

## readonly（ルール10）

- オブジェクト型のフィールドはすべて `readonly` を付ける。配列は `readonly T[]`。
- `readonly T[]` の値は `push` できないので、`[...xs, x]` や `map` / `filter` / `reduce` で新しい配列を作る。
- `as const` は値を読み取り専用のリテラル型にするだけなので、ドメインで使ってよい。

## undefined と省略可能なフィールド

- 「値がないかもしれない」は `T | undefined` で表す。省略可能なフィールド（`x?: T`）より、`readonly x: T | undefined` と書いて必ず指定させる方が、作り忘れを防げる。
- tsconfig の `exactOptionalPropertyTypes` を有効にしておくと、`x?: T` に `undefined` を明示的に代入できなくなり、2つの書き方が混ざらない。
- `noUncheckedIndexedAccess` を有効にしておくと、`xs[0]` が `T | undefined` になる。分割代入（`const [first] = xs`）も同じ。

## 金額と number

`number` は2進の浮動小数点数なので、`0.1 + 0.2 !== 0.3` になる。
本番の金額は、整数の最小単位（円、セント）で持つか、decimal のライブラリ（decimal.js など）を使う。
どちらにしても、制約付きの型（`Price`）の中に閉じ込め、ドメインの外に生の値を出さない。
お手本の見積もりの金額（`src/catalog/domain/common/simple-types.ts` の `Money`）は、値は `number` のまま、計算（合計・割引の切り捨て・差し引き）だけを 0.01 単位の整数で行い、切り捨ての結果が誤差で変わらないようにしている（小計 1004.50 の5% は 50.22）。

## import

- 型だけを使うときは `import type` にする（tsconfig の `verbatimModuleSyntax` で強制される）。
- ワークフローの外からは、そのフォルダーの `index.ts` から import する（`../domain/place-order`）。`internal-types.ts` や `implementation.ts` を直接 import しない（dependency-cruiser で検査）。
- 他のコンテキストからは `contracts` だけを import する（`../../catalog/contracts`）。
- パスの別名（`@/ordering/...`）を使う場合は、dependency-cruiser の設定で tsconfig を読み込ませ、規則がパスで判定できることを確かめる。

## TypeScript のバージョン

typescript-eslint は作成時点で TypeScript 7（Go への移植版）に対応していないため、お手本は TypeScript 6.0 系にしている。
型情報を使う lint（網羅性の検査など）はルールの強制に欠かせないので、typescript-eslint が対応してから上げる。
