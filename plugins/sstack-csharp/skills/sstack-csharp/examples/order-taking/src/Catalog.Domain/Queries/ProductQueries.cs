using Catalog.Domain.Common;

namespace Catalog.Domain.Queries;

// 薄いクエリ（ルール11）。
// 検証も計算もなく「読み込んで、見てよいものに絞り込む」だけなので、ワークフローのように PublicTypes / Implementation に分けない。
// それでも「何を返すか」はアプリケーションの振る舞いなので Domain に置き、Infrastructure には読み込みの実装だけを書く。
// 見てよいかの判定は必ずポリシーを通す。ポリシーを通さずにデータを返す入口を作らないよう、画面向けのクエリは必ず Actor を受け取る。

// ---- 依存（読み込み） ----
public delegate IReadOnlyList<Product> LoadProducts();
public delegate Product? LoadProduct(CatalogProductCode productCode);

// ---- クエリの型（ワークフローと同じく delegate にして、合成ルートで組み立てる） ----

/// <summary>画面向け: 操作している人が見てよい製品の一覧</summary>
public delegate IReadOnlyList<Product> ListVisibleProducts(Actor actor);

/// <summary>画面向け: 操作している人が見てよければ、その製品</summary>
public delegate Product? FindVisibleProduct(Actor actor, CatalogProductCode productCode);

/// <summary>他のコンテキスト向け（Contracts の ICatalogQueries）: 注文できる製品だけ</summary>
public delegate Product? FindOrderableProduct(CatalogProductCode productCode);

public static class ProductQueries
{
    public static ListVisibleProducts ListVisible(LoadProducts loadProducts) =>
        actor => loadProducts().Where(product => ProductAccessPolicy.CanView(actor, product.Visibility)).ToList();

    public static FindVisibleProduct FindVisible(LoadProduct loadProduct) =>
        (actor, productCode) =>
            loadProduct(productCode) is { } product && ProductAccessPolicy.CanView(actor, product.Visibility)
                ? product
                : null;

    public static FindOrderableProduct FindOrderable(LoadProduct loadProduct) =>
        productCode =>
            loadProduct(productCode) is { } product && ProductAccessPolicy.IsOrderable(product.Visibility)
                ? product
                : null;
}
