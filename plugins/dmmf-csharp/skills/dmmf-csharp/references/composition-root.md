# 合成ルートを .NET の DI で組み立てる

ドメインは依存を「名前付きの delegate 型」で受け取るだけで、DI のことは知らない。
.NET の DI は各コンテキストの Infrastructure 層で、インフラの実装を解決してワークフローを組み立てるために使う。
実物は `examples/order-taking/src/Ordering.Infrastructure/PlaceOrder/PlaceOrderCompositionRoot.cs` と `OrderingModule.cs`。

## 形

```csharp
// Ordering.Infrastructure/PlaceOrder/PlaceOrderCompositionRoot.cs — ワークフローごとの登録
internal static class PlaceOrderCompositionRoot
{
    public static IServiceCollection AddPlaceOrderWorkflow(this IServiceCollection services)
    {
        // 1. インフラの実装と、他のコンテキストとの腐敗防止層を登録する
        //    （DbContext、HttpClient、ILogger などはコンストラクタ注入でよい）
        services.AddScoped<CatalogAdapter>();
        services.AddScoped<AddressValidationClient>();
        services.AddScoped<EmailSender>();
        //    （保存の依存の実装 OrderStore は、コンテキストの AddOrdering() で登録する）

        // 2. それらを解決して、ワークフローの delegate を組み立てて登録する
        services.AddScoped<PlaceOrderWorkflow>(sp =>
        {
            var catalog = sp.GetRequiredService<CatalogAdapter>();
            var addresses = sp.GetRequiredService<AddressValidationClient>();
            var email = sp.GetRequiredService<EmailSender>();
            var orders = sp.GetRequiredService<OrderStore>();

            return Workflow.Create(
                checkProductCodeExists: catalog.Exists,
                checkAddressExists: addresses.CheckAsync,
                getProductPrice: catalog.GetPrice,
                createAcknowledgmentLetter: AcknowledgmentLetter.Create,
                sendAcknowledgment: email.SendAsync,
                savePlacedOrder: orders.SavePlacedAsync);   // 保存も依存。ワークフローの中で呼ばれる
        });

        return services;
    }
}
```

```csharp
// Ordering.Infrastructure/OrderingModule.cs — コンテキストの入口
public static class OrderingModule
{
    public static IServiceCollection AddOrdering(this IServiceCollection services)
    {
        services.AddSingleton<OrderingDatabase>();
        services.AddScoped<OrderingSession>();   // 本番では DbContext（Scoped）
        services.AddScoped<OrderStore>();        // ワークフローの保存・読み込みの依存の実装
        services.AddPlaceOrderWorkflow();
        return services;
    }

    public static IEndpointRouteBuilder MapOrderingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderWorkflow placeOrder) => { ... });
        return app;
    }
}
```

```csharp
// Host/Program.cs — 呼ぶだけ
builder.Services.AddCatalog();
builder.Services.AddOrdering();
...
app.MapCatalogEndpoints();
app.MapOrderingEndpoints();
```

## 決まりごと

- **登録するのは delegate 型。** ドメインのワークフローは `PlaceOrderWorkflow` のような名前付きの delegate 型として登録し、使う側もその型で受け取る。`Func<...>` で登録すると、同じシグネチャの依存同士がぶつかる。
- **ドメインの依存（`CheckProductCodeExists` など）は個別に登録しない。** 組み立てはワークフローのファクトリの中で行い、何がどの実装につながっているかを1か所で読めるようにする。
- **インフラのクラスにはメソッドを用意し、メソッドグループで渡す。** `catalog.Exists` のように渡せば、delegate 型への変換はコンパイラが確認する。インフラのクラスがドメインのインターフェースを実装する必要はない。
- **他のコンテキストのものは、相手の Contracts（`ICatalogQueries` など）を腐敗防止層で包んでから渡す。** 相手の Contracts の実装は、相手の `AddCatalog()` が登録する。
- **保存の依存の実装は、Scoped の `DbContext` を使うクラスのメソッドにする。** `OrderStore.SavePlacedAsync` のように、状態とアウトボックスを `DbContext` に追加して `SaveChangesAsync` を呼ぶ（1回の呼び出しが1つのトランザクション）。同じスコープのハンドラーが記録した処理済みのメッセージ ID も、同じ `SaveChangesAsync` に入る。エンドポイントやハンドラーで `SaveChanges` を呼んで保存の順番を決めない（アプリケーションの振る舞いを Infrastructure に書かない。ルール7）。
- **ライフタイムは依存の中で最も短いものに合わせる。** `DbContext` を使う実装が Scoped なら、ワークフローの delegate も Scoped にする。Singleton にすると、Scoped の依存を閉じ込めてしまう（captive dependency）。
- **登録コードはワークフローごとの拡張メソッド（`AddPlaceOrderWorkflow()`）にまとめ、コンテキストの `AddOrdering()` から呼ぶ。** Host は `AddOrdering()` を呼ぶだけにする。
- **ドメインに DI を持ち込まない。** `IServiceProvider`、`GetRequiredService`、`[FromServices]`、コンストラクタ注入のサービスクラスはドメイン層に書かない。サービスロケーター（ドメインの中で `IServiceProvider` から取り出す）は禁止。
- **テストではコンテナを使わない。** `Workflow.Create` にラムダを渡して組み立てる。DI の登録が正しいかを確かめたい場合だけ、`ServiceCollection` に `AddCatalog()` と `AddOrdering()` を登録し、`ValidateOnBuild` と `ValidateScopes` を有効にして `GetRequiredService<PlaceOrderWorkflow>()` が解決できるかを確認するテストを書く（`CompositionRootTests.cs`）。

## 同期の依存と非同期の依存

本の例では `CheckProductCodeExists` や `GetProductPrice` は同期の関数だが、本番で DB を引くなら同期のままにはしない。次のどちらかにする。
- delegate を `Task<...>` を返す形に変え、ワークフローの中で `await` する（お手本の `GetAvailableStock`、`FindOrder`）。
- 必要なデータ（製品の一覧や価格表など）をまとめて読み込む delegate を作り、ワークフローの最初に呼んで、その後の判断を純粋関数にする。どちらの場合も、読み込みはワークフローの中で行う（呼び出し側が読み込んで値で渡す形にすると、何を読むかが Infrastructure に漏れる）。
