# ワークフローやドメイン（コンテキスト）をまたぐ依存

実物は `examples/order-taking/src/OrderTaking.Api/PlaceOrder/CatalogAdapter.cs`（注文 → カタログ）。

## 原則

- **ワークフローから別のワークフローを呼ばない。** ワークフローは「コマンドを受けてイベントを返す入口」。入口から別の入口を呼ぶと、エラー型・イベント・トランザクションの境界が絡み合う。
- **別のコンテキストの内部（型、リポジトリ、テーブル）を直接使わない。**
- **使う側が「自分に必要なもの」を自分の言葉で delegate 型として宣言し、合成ルートの腐敗防止層で相手の公開 API につなぐ。**

## 同じコンテキストの中で共有したいとき

| 共有したいもの | どうするか |
|---|---|
| 複数のワークフローで使う型（`EmailAddress`、`CustomerId` など） | ワークフロー専用の型ファイルから、そのコンテキストの `Common` に移す |
| 共通の処理（住所の検証、金額の計算など） | ワークフローを呼ぶのではなく、`Common` の静的クラスの純粋関数に切り出し、両方のワークフローから使う |
| 共通の依存（製品の存在確認など） | delegate 型を `Common` に移し、両方のワークフローの引数にする |

```csharp
// Common/AddressValidation.cs — 2つのワークフローで使う検証を純粋関数として切り出す
public static class AddressValidation
{
    public static Result<Address, ValidationError> ToAddress(CheckedAddress address) => ...;
}
```

## 別のコンテキストのものを使いたいとき

例：注文コンテキストのワークフローが、カタログ コンテキストの製品情報を使う。

### 1. 使う側（注文）が、必要なものを自分の言葉で宣言する

```csharp
// 注文コンテキストの PublicTypes.cs
public delegate bool CheckProductCodeExists(ProductCode productCode);
public delegate Price GetProductPrice(ProductCode productCode);
```

- 型は注文の言葉（`ProductCode`、`Price`）で書く。カタログの型（`ProductSummary`）は出てこない。
- 必要なものだけを宣言する。「カタログのリポジトリ全体」を受け取らない。

### 2. 提供する側（カタログ）は、公開 API を用意する

```csharp
// カタログ コンテキストの公開契約
public sealed record ProductSummary(string ProductCode, string Name, decimal UnitPrice);
public sealed class ProductQueries(ProductStore store) { public ProductSummary? FindByCode(string code) => ...; }
```

### 3. 合成ルートの腐敗防止層でつなぐ

```csharp
// API 層: カタログの公開 API を、注文の delegate 型に合わせて変換する
internal sealed class CatalogAdapter(ProductQueries products)
{
    public bool Exists(ProductCode productCode) => products.FindByCode(productCode.Code) is not null;

    public Price GetPrice(ProductCode productCode) =>
        products.FindByCode(productCode.Code) is { } product
            ? Price.Create("Price", product.UnitPrice).ValueOrThrow()
            : throw new InvalidOperationException(...);
}

// 合成ルート
var catalog = sp.GetRequiredService<CatalogAdapter>();
return Workflow.Create(checkProductCodeExists: catalog.Exists, getProductPrice: catalog.GetPrice, ...);
```

- 注文のドメインはカタログを知らず、カタログも注文を知らない。プロジェクト参照もしない。
- カタログ側の契約が変わっても、直すのは腐敗防止層だけで済む。
- 相手の公開 API（クエリ、HTTP API、公開 DTO）につなぐ。相手のテーブルを直接読むのは最後の手段。

## 処理の結果を別のコンテキストに知らせたいとき

呼び出しではなくイベントで知らせる。ワークフローが返したイベント（`OrderPlaced`、`BillableOrderPlaced` など）を、API 層やメッセージングで相手のコンテキストに届け、相手が自分のワークフローを起動する。
相手に送るイベントは DTO に変換し、ドメイン型をそのまま渡さない。

## 型の重複と DRY

- カタログの「製品」と注文の「製品」のように、コンテキストごとに似た型ができるのは**重複ではなく意図的なもの**。名前が同じでも意味と変わる理由が違うので、共有すると片方の都合でもう片方が壊れる。
- DRY は「同じ知識を2か所に書かない」こと。「似たコードを1つにまとめる」ことではない。
- コンテキストをまたいで共有するのは、本当に意味が同じ小さな型（`Result`、`EmailAddress` など）だけにして、共有カーネルとして変更を慎重に扱う。

## アーキテクチャテスト

コンテキスト同士が互いに依存していないことをテストで確かめる。

```csharp
Types.InAssembly(orderingDomainAssembly).ShouldNot().HaveDependencyOn("OrderTaking.Catalog").GetResult();
Types.InAssembly(catalogAssembly).ShouldNot().HaveDependencyOnAny("OrderTaking.PlaceOrder", "OrderTaking.Common").GetResult();
```
