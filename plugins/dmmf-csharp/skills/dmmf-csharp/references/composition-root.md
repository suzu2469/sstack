# 合成ルートを .NET の DI で組み立てる

ドメインは依存を「名前付きの delegate 型」で受け取るだけで、DI のことは知らない。
.NET の DI は境界の層（API プロジェクトなど）で、インフラの実装を解決してワークフローを組み立てるために使う。
実物は `examples/order-taking/src/OrderTaking.Api/PlaceOrder/PlaceOrderCompositionRoot.cs`。

## 形

```csharp
public static class PlaceOrderCompositionRoot
{
    public static IServiceCollection AddPlaceOrderWorkflow(this IServiceCollection services)
    {
        // 1. インフラの実装を登録する（DbContext、HttpClient、ILogger などはコンストラクタ注入でよい）
        services.AddScoped<ProductCatalog>();
        services.AddScoped<AddressValidationClient>();
        services.AddScoped<EmailSender>();

        // 2. それらを解決して、ワークフローの delegate を組み立てて登録する
        services.AddScoped<PlaceOrderWorkflow>(sp =>
        {
            var catalog = sp.GetRequiredService<ProductCatalog>();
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
// Program.cs
builder.Services.AddPlaceOrderWorkflow();

app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderWorkflow placeOrder) =>
{
    var result = await placeOrder(form.ToUnvalidatedOrder());
    ...
});
```

## 決まりごと

- **登録するのは delegate 型。** ドメインのワークフローは `PlaceOrderWorkflow` のような名前付きの delegate 型として登録し、使う側もその型で受け取る。`Func<...>` で登録すると、同じシグネチャの依存同士がぶつかる。
- **ドメインの依存（`CheckProductCodeExists` など）は個別に登録しない。** 組み立てはワークフローのファクトリの中で行い、何がどの実装につながっているかを1か所で読めるようにする。
- **インフラのクラスにはメソッドを用意し、メソッドグループで渡す。** `catalog.Exists` のように渡せば、delegate 型への変換はコンパイラが確認する。インフラのクラスがドメインのインターフェースを実装する必要はない。
- **ライフタイムは依存の中で最も短いものに合わせる。** `DbContext` を使う実装が Scoped なら、ワークフローの delegate も Scoped にする。Singleton にすると、Scoped の依存を閉じ込めてしまう（captive dependency）。
- **登録コードは機能ごとの拡張メソッドにまとめる。** `AddPlaceOrderWorkflow()` のように、ワークフローごとに1つ。`Program.cs` はそれを呼ぶだけにする。
- **ドメインに DI を持ち込まない。** `IServiceProvider`、`GetRequiredService`、`[FromServices]`、コンストラクタ注入のサービスクラスはドメイン層に書かない。サービスロケーター（ドメインの中で `IServiceProvider` から取り出す）は禁止。
- **テストではコンテナを使わない。** `Workflow.Create` にラムダを渡して組み立てる。DI の登録が正しいかを確かめたい場合だけ、`ServiceCollection` を組み立てて `GetRequiredService<PlaceOrderWorkflow>()` が解決できるかを確認する統合テストを書く。

## 同期の依存と非同期の依存

本の例では `CheckProductCodeExists` や `GetProductPrice` は同期の関数だが、本番で DB を引くなら同期のままにはしない。次のどちらかにする。
- 先に必要なデータ（製品の一覧や価格表など）を非同期で読み込み、値としてワークフローに渡す（読み込み → 純粋な処理 → 書き込み）。
- delegate を `Task<...>` を返す形に変え、ワークフローの中で `await` する。
