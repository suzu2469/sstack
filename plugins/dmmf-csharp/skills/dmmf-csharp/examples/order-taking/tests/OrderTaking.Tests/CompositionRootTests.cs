using Microsoft.Extensions.DependencyInjection;
using OrderTaking.Api.Catalog;
using OrderTaking.Api.PlaceOrder;
using OrderTaking.PlaceOrder;

namespace OrderTaking.Tests;

// DI の登録が正しいか（解決できるか、ライフタイムの不整合がないか）だけを確かめる。
// ワークフローの振る舞いは PlaceOrderTests でコンテナを使わずにテストする。
public class CompositionRootTests
{
    [Fact]
    public void PlaceOrderWorkflowをDIから解決できる()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddCatalog();
        services.AddPlaceOrderWorkflow();

        // ValidateScopes: Singleton が Scoped を閉じ込めていないかを検査する
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        using var scope = provider.CreateScope();

        var workflow = scope.ServiceProvider.GetRequiredService<PlaceOrderWorkflow>();

        Assert.NotNull(workflow);
    }
}
