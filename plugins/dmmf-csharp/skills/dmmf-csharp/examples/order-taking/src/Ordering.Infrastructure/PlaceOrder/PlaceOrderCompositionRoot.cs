using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.PlaceOrder;

namespace Ordering.Infrastructure.PlaceOrder;

// PlaceOrder ワークフローの合成ルート（ルール7）。OrderingModule.AddOrdering() から呼ばれる。
// インフラの実装は .NET の DI で解決し、それを使ってワークフローの delegate を組み立てて登録する。
// ドメインは DI を知らない。何がどの実装につながっているかは、このファイルだけを読めば分かる。
internal static class PlaceOrderCompositionRoot
{
    public static IServiceCollection AddPlaceOrderWorkflow(this IServiceCollection services)
    {
        // 1. インフラの実装と、他のコンテキストとの腐敗防止層を登録する
        //    本番で DbContext を使うなら Scoped になるので、それに合わせて Scoped にしておく
        //    （CatalogAdapter が使う ICatalogQueries は、カタログ側の AddCatalog() で登録される）
        services.AddScoped<CatalogAdapter>();
        services.AddScoped<AddressValidationClient>();
        services.AddScoped<EmailSender>();

        // 2. それらを解決して、ワークフローの delegate を組み立てて登録する
        //    ライフタイムは依存の中で最も短いもの（Scoped）に合わせる
        //    （OrderStore は OrderingModule.AddOrdering() で登録される）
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
                savePlacedOrder: orders.SavePlacedAsync);
        });

        return services;
    }
}
