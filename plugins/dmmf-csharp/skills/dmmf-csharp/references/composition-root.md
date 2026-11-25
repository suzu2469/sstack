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

        // 2. それらを解決して、ワークフローの delegate を組み立てて登録する
        services.AddScoped<PlaceOrderWorkflow>(sp =>
        {
            var catalog = sp.GetRequiredService<CatalogAdapter>();
            var addresses = sp.GetRequiredService<AddressValidationClient>();
            var email = sp.GetRequiredService<EmailSender>();

            return Workflow.Create(
                checkProductCodeExists: catalog.Exists,
                checkAddressExists: addresses.CheckAsync,
                getProductPrice: catalog.GetPrice,
                createAcknowledgmentLetter: AcknowledgmentLetter.Create,
                sendAcknowledgment: email.SendAsync);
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
- **ライフタイムは依存の中で最も短いものに合わせる。** `DbContext` を使う実装が Scoped なら、ワークフローの delegate も Scoped にする。Singleton にすると、Scoped の依存を閉じ込めてしまう（captive dependency）。
- **登録コードはワークフローごとの拡張メソッド（`AddPlaceOrderWorkflow()`）にまとめ、コンテキストの `AddOrdering()` から呼ぶ。** Host は `AddOrdering()` を呼ぶだけにする。
- **ドメインに DI を持ち込まない。** `IServiceProvider`、`GetRequiredService`、`[FromServices]`、コンストラクタ注入のサービスクラスはドメイン層に書かない。サービスロケーター（ドメインの中で `IServiceProvider` から取り出す）は禁止。
- **テストではコンテナを使わない。** `Workflow.Create` にラムダを渡して組み立てる。DI の登録が正しいかを確かめたい場合だけ、`ServiceCollection` に `AddCatalog()` と `AddOrdering()` を登録し、`ValidateOnBuild` と `ValidateScopes` を有効にして `GetRequiredService<PlaceOrderWorkflow>()` が解決できるかを確認するテストを書く（`CompositionRootTests.cs`）。

## 同期の依存と非同期の依存

本の例では `CheckProductCodeExists` や `GetProductPrice` は同期の関数だが、本番で DB を引くなら同期のままにはしない。次のどちらかにする。
- 先に必要なデータ（製品の一覧や価格表など）を非同期で読み込み、値としてワークフローに渡す（読み込み → 純粋な処理 → 書き込み）。
- delegate を `Task<...>` を返す形に変え、ワークフローの中で `await` する。
