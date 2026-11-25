# ワークフローにするか、しないか

DMMF の型とパイプラインは、守るべきルールや状態の変化がある処理を安全に書くための道具。
何もない処理に当てはめると、型と変換コードが増えるだけになる。実物は `examples/order-taking/src/Catalog.Infrastructure/`。

## 判断基準

| 処理の種類 | 例 | 作り方 |
|---|---|---|
| 状態を変える処理で、検証・業務ルール・状態の遷移・イベントの発行のどれかがある | 注文を受け付ける、キャンセルする、会員ランクを上げる | **ワークフロー**（制約付きの型、状態ごとの型、Result、イベント） |
| 読み取り（クエリ） | 製品一覧、顧客の詳細、注文履歴 | **Infrastructure 層のクエリのクラス**。保存データ（DB や読み取り用のモデル）から直接 DTO を作って返す。ドメイン型を経由しない |
| 単純な CRUD | マスタの登録・更新・削除 | **Infrastructure 層で、入力 DTO の検証 + 保存**。制約付きの型や状態ごとの型は作らない |

迷ったら「この処理には、破ると困るルールがあるか」「処理の結果、他に知らせるべきこと（イベント）が起きるか」を考える。どちらもなければワークフローにしない。

## 読み取り（クエリ）

```csharp
// Catalog.Infrastructure: 業務ルールも状態の変化もないので、ワークフローにせず保存データから直接返す
internal sealed class ProductQueries(ProductStore store) : ICatalogQueries
{
    public ProductSummary? FindByCode(string productCode) => store.Find(productCode);
    public IReadOnlyList<ProductSummary> List() => store.All();
}

// Catalog.Infrastructure/CatalogModule.cs
app.MapGet("/products", ([FromServices] ICatalogQueries products) => Results.Ok(products.List()));
```

- 画面のために複数のコンテキストの情報を合わせたいときは、画面用の BFF やクエリ専用の層で、各コンテキストの Contracts のクエリ結果を組み合わせる。ドメインのワークフロー同士をつながない。
- 本番で DB を使うなら、EF Core の `AsNoTracking()` や Dapper で DTO に直接射影してよい。

## 単純な CRUD

```csharp
internal sealed class ProductCommands(ProductStore store)
{
    public IReadOnlyList<string> Upsert(UpsertProductRequest request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.ProductCode)) errors.Add("ProductCode は必須です");
        // ...
        if (errors.Count > 0) return errors;

        store.Save(new ProductSummary(request.ProductCode!, request.Name!, request.UnitPrice));
        return [];
    }
}
```

## 格上げの合図

最初は単純な CRUD でも、次のような変化が出てきたらワークフローに格上げする。
- 「在庫がないと登録できない」のような業務ルールが入ってきた
- 状態（下書き → 公開 → 終了 など）によって、できる操作が変わるようになった
- 処理の結果を他のコンテキストに知らせる必要が出てきた（イベント）
- `if` による条件分岐が増え、どの組み合わせが正しいのか分かりにくくなった

## コンテキスト全体で見た場合

DMMF の書き方に力を入れるのは、競争力の源になるコアドメイン。補助的な領域や汎用的な領域は、もっと簡単な作りでよい。
同じシステムの中に、ワークフローで作るコンテキスト（例：注文）と、クエリと CRUD だけのコンテキスト（例：カタログ）が混ざっていてよい。
ただしプロジェクト構成（Contracts / Domain / Infrastructure）はどちらも同じにし、違いは Domain 層が厚いか空かだけにする（`references/project-structure.md`）。格上げするときは、空の `X.Domain` にワークフローを足すだけで済む。
