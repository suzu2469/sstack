using Inventory.Domain.Common;
using Inventory.Domain.ReserveStock;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel;

namespace Inventory.Infrastructure;

// 在庫コンテキストの入口。Host はこれを呼ぶだけにする。
// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。
public static class InventoryModule
{
    public static IServiceCollection AddInventory(this IServiceCollection services)
    {
        services.AddSingleton<InventoryDatabase>();
        services.AddSingleton<IOutboxSource>(sp => sp.GetRequiredService<InventoryDatabase>());

        services.AddScoped<ReserveStockWorkflow>(sp =>
        {
            var database = sp.GetRequiredService<InventoryDatabase>();
            return ReserveStockImplementation.Create(
                getAvailableStock: code =>
                    StockQuantity.Create("Stock", database.AvailableOf(code.Value)).ValueOrThrow());
        });

        services.AddScoped<IMessageHandler, OrderPlacedHandler>();
        return services;
    }
}
