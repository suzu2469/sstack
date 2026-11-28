using Inventory.Domain.ReserveStock;
using Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Inventory.Infrastructure;

// 在庫コンテキストの入口。Host はこれを呼ぶだけにする。
// 在庫には今のところ HTTP のエンドポイントはなく、注文のイベントを受けて動く。
public static class InventoryModule
{
    public static IServiceCollection AddInventory(this IServiceCollection services)
    {
        services.AddSingleton<InventoryDatabase>();
        services.AddSingleton<IOutboxSource>(sp => sp.GetRequiredService<InventoryDatabase>());

        // メッセージごとの読み書きと、ワークフローの保存・読み込みの依存の実装（本番では DbContext と同じ Scoped）
        services.AddScoped<InventorySession>();
        services.AddScoped<StockStore>();

        services.AddScoped<ReserveStockWorkflow>(sp =>
        {
            var stock = sp.GetRequiredService<StockStore>();
            return ReserveStockImplementation.Create(
                getAvailableStock: stock.GetAvailableAsync,
                saveStockReservation: stock.SaveReservationAsync);
        });

        services.AddScoped<IMessageHandler, OrderPlacedHandler>();
        return services;
    }
}
