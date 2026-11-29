using Microsoft.Extensions.DependencyInjection;
using Catalog.Domain.QuotePrice;
using Catalog.Domain.RegisterProduct;
using Catalog.Infrastructure;
using Inventory.Domain.ReserveStock;
using Inventory.Infrastructure;
using Messaging;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure;

namespace OrderTaking.Tests;

// DI の登録が正しいか（解決できるか、ライフタイムの不整合がないか）だけを確かめる。
// ワークフローの振る舞いは PlaceOrderTests でコンテナを使わずにテストする。
public class CompositionRootTests
{
    [Fact]
    public void すべてのワークフローをDIから解決できる()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMessaging();
        services.AddCatalog();
        services.AddOrdering();
        services.AddInventory();

        // ValidateScopes: Singleton が Scoped を閉じ込めていないかを検査する
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        });
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<PlaceOrderWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RegisterProductWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<QuotePriceWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Catalog.Domain.Queries.ListVisibleProducts>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Catalog.Contracts.ICatalogQueries>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ApplyStockReservationWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ReserveStockWorkflow>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<Ordering.Domain.AcknowledgeOrder.AcknowledgeOrderWorkflow>());
        Assert.Equal(4, scope.ServiceProvider.GetServices<IMessageHandler>().Count());
    }
}
