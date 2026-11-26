# ワークフローにするか、しないか

DMMF の型とパイプラインは、守るべきルールや状態の変化がある処理を安全に書くための道具。
何もない処理に当てはめると、型と変換コードが増えるだけになる。実物は `examples/order-taking/src/catalog/infrastructure/`。

## 判断基準

| 処理の種類 | 例 | 作り方 |
|---|---|---|
| 状態を変える処理で、検証・業務ルール・状態の遷移・イベントの発行のどれかがある | 注文を受け付ける、キャンセルする、会員ランクを上げる | **ワークフロー**（制約付きの型、状態ごとの型、Result、イベント） |
| 読み取り（クエリ） | 製品一覧、顧客の詳細、注文履歴 | **infrastructure 層のクエリの関数**。保存データ（DB や読み取り用のモデル）から直接 DTO を作って返す。ドメイン型を経由しない |
| 単純な CRUD | マスタの登録・更新・削除 | **infrastructure 層で、入力 DTO の検証（zod でよい）+ 保存**。制約付きの型や状態ごとの型は作らない |

迷ったら「この処理には、破ると困るルールがあるか」「処理の結果、他に知らせるべきこと（イベント）が起きるか」を考える。どちらもなければワークフローにしない。

## 読み取り（クエリ）

```ts
// src/catalog/infrastructure/product-queries.ts
// 業務ルールも状態の変化もないので、ワークフローにせず保存データから直接返す
export const findByCode =
  (store: ProductStore) =>
  (productCode: string): ProductSummary | undefined =>
    store.find(productCode);

export const listAll = (store: ProductStore) => (): readonly ProductSummary[] => store.all();
```

- 画面のために複数のコンテキストの情報を合わせたいときは、画面用の BFF やクエリ専用の層で、各コンテキストの contracts のクエリ結果を組み合わせる。ドメインのワークフロー同士をつながない。
- 本番で DB を使うなら、Kysely、Drizzle、Prisma などで DTO の形に直接読み込んでよい。

## 単純な CRUD

```ts
// src/catalog/infrastructure/product-commands.ts
export const UpsertProductRequest = z.object({
  productCode: z.string().trim().min(1, "productCode は必須です"),
  name: z.string().trim().min(1, "name は必須です"),
  unitPrice: z.number().min(0, "unitPrice は0以上にしてください"),
});

export const upsert =
  (store: ProductStore) =>
  (body: unknown): Result<undefined, readonly string[]> => {
    const request = UpsertProductRequest.safeParse(body);
    if (!request.success) return err(request.error.issues.map((issue) => issue.message));
    store.save(request.data);
    return ok(undefined);
  };
```

CRUD の入力チェックは zod に書いてよい。業務ルールがないので、ドメインの制約付きの型を作るまでもない。
ワークフローに格上げしたら、業務ルールは zod からドメインの制約付きの型に移し、zod には形の確認だけを残す（ルール8）。

## 格上げの合図

最初は単純な CRUD でも、次のような変化が出てきたらワークフローに格上げする。
- 「在庫がないと登録できない」のような業務ルールが入ってきた
- 状態（下書き → 公開 → 終了 など）によって、できる操作が変わるようになった
- 処理の結果を他のコンテキストに知らせる必要が出てきた（イベント）
- `if` による条件分岐が増え、どの組み合わせが正しいのか分かりにくくなった

## コンテキスト全体で見た場合

DMMF の書き方に力を入れるのは、競争力の源になるコアドメイン。補助的な領域や汎用的な領域は、もっと簡単な作りでよい。
同じシステムの中に、ワークフローで作るコンテキスト（例：注文）と、クエリと CRUD だけのコンテキスト（例：カタログ）が混ざっていてよい。
ただしフォルダー構成（contracts / domain / infrastructure）はどちらも同じにし、違いは domain 層が厚いか空かだけにする（`references/project-structure.md`）。格上げするときは、空の domain にワークフローを足すだけで済む。
