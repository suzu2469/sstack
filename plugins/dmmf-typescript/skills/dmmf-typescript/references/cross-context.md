# ワークフローやドメイン（コンテキスト）をまたぐ依存

実物は `examples/order-taking/src/ordering/infrastructure/place-order/catalog-adapter.ts`（注文 → カタログ）。

## 原則

- **ワークフローから別のワークフローを呼ばない。** ワークフローは「コマンドを受けてイベントを返す入口」。入口から別の入口を呼ぶと、エラー型・イベント・トランザクションの境界が絡み合う。
- **別のコンテキストの内部（型、リポジトリ、テーブル）を直接使わない。**
- **使う側が「自分に必要なもの」を自分の言葉で関数の型として宣言し、自分の infrastructure 層の腐敗防止層で、相手の contracts につなぐ。**

## 同じコンテキストの中で共有したいとき

| 共有したいもの | どうするか |
|---|---|
| 複数のワークフローで使う型（`EmailAddress`、`CustomerId` など） | ワークフローのフォルダーから、そのコンテキストの `domain/common` に移す |
| 共通の処理（住所の検証、金額の計算など） | ワークフローを呼ぶのではなく、`common` の純粋関数に切り出し、両方のワークフローから使う |
| 共通の依存（製品の存在確認など） | 関数の型を `common` に移し、両方のワークフローの依存にする |

```ts
// domain/common/addressing.ts — 2つのワークフローで使う検証を純粋関数として切り出す
export const toAddress = ({ address }: CheckedAddress): Result<Address, ValidationError> => { ... };
```

`common` は個々のワークフローを import しない（dependency-cruiser の `domain-common-not-workflows` で検査）。

## 別のコンテキストのものを使いたいとき

例：注文コンテキストのワークフローが、カタログ コンテキストの製品情報を使う。

### 1. 使う側（注文）が、必要なものを自分の言葉で宣言する

```ts
// src/ordering/domain/place-order/public-types.ts
export type CheckProductCodeExists = (productCode: ProductCode) => boolean;
export type GetProductPrice = (productCode: ProductCode) => Price;
```

- 型は注文の言葉（`ProductCode`、`Price`）で書く。カタログの型（`ProductSummary`）は出てこない。
- 必要なものだけを宣言する。「カタログのリポジトリ全体」を受け取らない。

### 2. 提供する側（カタログ）は、contracts に公開契約を用意する

```ts
// src/catalog/contracts/index.ts — 他のコンテキストはここだけを import する
export type ProductSummary = { readonly productCode: string; readonly name: string; readonly unitPrice: number };

/** 公開する問い合わせ（関数のオブジェクト） */
export type CatalogQueries = {
  /** 注文できる（公開中の）製品を探す */
  readonly findOrderableByCode: (productCode: string) => ProductSummary | undefined;
};

// src/catalog/domain/product-queries.ts — 何を返すか（注文できる製品だけ）はカタログの domain が決める
export const findOrderableProduct = (loadProduct: LoadProduct) => (productCode: CatalogProductCode) => { ... };

// src/catalog/infrastructure/catalog-queries.ts — 契約の形との変換だけ
export const createCatalogQueries = (findOrderable: ...): CatalogQueries => ({
  findOrderableByCode: (productCode) => { ... },   // 製品コードを検証 → findOrderable → ProductSummary に変換
});
```

### 3. 使う側の infrastructure 層の腐敗防止層でつなぐ

```ts
// src/ordering/infrastructure/place-order/catalog-adapter.ts — catalog/contracts だけを import する
export const checkProductCodeExists =
  (catalog: CatalogQueries): CheckProductCodeExists =>
  (productCode) =>
    catalog.findOrderableByCode(ProductCode.value(productCode)) !== undefined;

export const getProductPrice = (catalog: CatalogQueries): GetProductPrice => (productCode) => { ... };

// src/ordering/infrastructure/ordering-module.ts — 合成ルート
export const compose = (catalog: CatalogQueries): OrderingServices => ({
  placeOrder: placeOrder({
    checkProductCodeExists: checkProductCodeExists(catalog),
    getProductPrice: getProductPrice(catalog),
    ...
  }),
});

// src/host/app.ts — 他のコンテキストには contracts の形だけを渡す
const catalog = CatalogModule.compose();
const ordering = OrderingModule.compose(catalog.queries);
```

- 注文のドメインはカタログを知らず、カタログも注文を知らない。注文の infrastructure が import するのはカタログの contracts だけ。
- カタログ側の契約が変わっても、直すのは腐敗防止層だけで済む。
- コンテキストが別のサービスに分かれているなら、contracts の実装を HTTP クライアントにすればよく、使う側は変わらない（そのときは関数の型を `Promise` を返す形にする）。相手のテーブルを直接読むのは最後の手段。
- contracts の関数は DB の接続（Drizzle の `Conn` など）を引数に取らず、呼ばれるたびに自分で接続を取る。contracts に ORM やフレームワークの型を出さないため。

## 両方向に問い合わせが必要なとき

例：ledger が group に名簿を聞き、group が ledger に「メンバーが立替で使われているか」を聞く。

- 相手に渡すのは問い合わせ（読み取り）の関数のオブジェクトだけにする。問い合わせは DB があれば作れ、相手のワークフローに依存しない。
- 合成ルートでは、先にすべてのコンテキストの問い合わせを作り（`createQueries()`）、そのあとワークフローを組み立てる（`compose(...)`）。こうすると組み立てが循環しない。

```ts
// src/host/composition.ts
const groupQueries = GroupModule.createQueries();
const ledgerQueries = LedgerModule.createQueries();

export const group = GroupModule.compose({ ledger: ledgerQueries });
export const ledger = LedgerModule.compose({ groups: groupQueries });
```

- 逆向きの参照は腐敗防止層の1ファイルに閉じ込め、dependency-cruiser で「そのファイルと `<ctx>-module.ts` だけが相手の contracts を import してよい」と検査する。向きのない側（identity など）が上位を import しないことも規則にする。
- 問い合わせ（読み取り）はまたいでよいが、書き込みは1つのトランザクションで1つのコンテキストだけにする（ルール15、`references/cross-context-updates.md`）。「確かめてから書くまで」の間の競合は、外部キーの制約（`RESTRICT` など）を最後の砦にし、インフラのエラーとして扱う。

## コンテキストをどこで分けるか

エンティティ（「グループに関するもの全部」）ではなく、**言葉と変わる理由** で分ける。例: 同じグループを扱っても、「メンバー管理（誰がいて何をしてよいか、招待）」と「お金（立替、精算）」は別のコンテキストにする。

分けてよいサイン:
- 片方だけが無関係な I/O や概念を持ち込む（招待のメール送信・トークン・有効期限・送信回数の上限など）。
- 使う側がすでに相手の情報を依存（関数の型）として受け取っている。継ぎ目がすでにあり、分けても使う側の型はほとんど変わらない。
- 変更の履歴（どの機能でどちらが変わったか）が分かれている。

分けると増えるもの（判断するときに必ず挙げる）:
- 相手のテーブルを JOIN していた画面用の読み取りが、contracts 経由の複数の問い合わせになる。
- 片方のルールが相手の事実を必要とする逆向きの参照（上の「両方向に問い合わせが必要なとき」）。
- 片方の操作がもう片方のテーブルを書いている箇所（更新日時の列、外部キーの `CASCADE` など）。ルール15に沿って、イベント＋アウトボックス、プロセス層の例外、やめる、のどれにするかを決める（`references/cross-context-updates.md`）。
- 両方で意味が同じ ID（`UserId`・`GroupId` など）は `src/shared-kernel` に移す。

ユーザーが分け方を提案したら、賛否・理由・増えるものを、今のコード（ファイルの大きさ、JOIN している箇所、実際の権限の確認）を根拠に示し、分けないほうがよい条件も添える。

## 処理の結果を別のコンテキストに知らせたいとき

呼び出しではなくイベントで知らせる。ワークフローが返したイベント（`OrderPlaced`、`BillableOrderPlaced` など）を、infrastructure 層で contracts のイベント DTO（`src/ordering/contracts`）に変換してメッセージングなどで届け、相手が自分のワークフローを起動する。
相手は送る側の contracts だけを import する。ドメイン型（ブランド型や判別共用体）をそのまま渡さない。

## 型の重複と DRY

- カタログの「製品」と注文の「製品」のように、コンテキストごとに似た型ができるのは**重複ではなく意図的なもの**。名前が同じでも意味と変わる理由が違うので、共有すると片方の都合でもう片方が壊れる。
- DRY は「同じ知識を2か所に書かない」こと。「似たコードを1つにまとめる」ことではない。
- コンテキストをまたいで共有するのは、本当に意味が同じ小さな型（`EmailAddress` など）だけにして、共有カーネル（`src/shared-kernel`）として変更を慎重に扱う。

## common を肥大化させない

`common` は「そのコンテキストの中で、複数のワークフローが使うもの」の置き場。システム全体の共通置き場ではない。
何もしなければ大きくなるので、次の運用で抑える。`common` が大きくなってきたこと自体を、設計を見直すサインとして扱う。

| タイミング | すること |
|---|---|
| 新しい型や関数を書くとき | まず使うワークフローのフォルダーの中に置く |
| 2つ目のワークフローで同じものが必要になったとき | `common` に移す。移す先は概念の名前のファイル（`common/addressing.ts` など） |
| 共通の関数に、ワークフローごとの分岐（フラグ引数など）が入り始めたとき | 共通化をやめ、それぞれのワークフローに戻す |
| 1つのワークフローでしか使われなくなったとき | そのワークフローに戻す |
| `common` のファイルが 300 行を超えたとき | 概念ごとにファイルを分ける |
| 名前を付けにくいものが溜まってきたとき | まだ見つかっていないドメインの概念がないか、ドメインエキスパートと話す |
| 特定の概念（価格計算など）ばかり増え続けるとき | その概念を別のコンテキストに切り出し、元のコンテキストからは腐敗防止層経由で使う |

```
domain/common/
  simple-types.ts       // 制約付きの単純型（小さく安定しているので集めてよい）
  addressing.ts         // 住所に関する型と純粋関数
  pricing.ts            // 価格計算に関する型と純粋関数
  utils.ts              // ✗ 何でも入る名前は付けない
```

## 依存の向きの検査

コンテキスト同士が contracts 以外で依存していないことは、dependency-cruiser で確かめる（詳細は `references/project-structure.md`）。

- `domain-only-own-domain-and-lib`：注文の domain はカタログに依存しない
- `infrastructure-only-other-contracts`：注文の infrastructure はカタログの contracts にだけ依存する
- `workflow-internals-private-across-workflows`：別のワークフローの内部を import しない
