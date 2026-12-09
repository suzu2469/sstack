using System.Diagnostics;
using Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure.AcknowledgeOrder;
using Ordering.Infrastructure.ApplyStockReservation;
using Ordering.Infrastructure.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure;

// 注文コンテキストの入口。Host はこの2つを呼ぶだけにする。
public static class OrderingModule
{
    public static IServiceCollection AddOrdering(this IServiceCollection services)
    {
        // 注文コンテキストの DB（アウトボックスもここにある）
        services.AddSingleton<OrderingDatabase>();
        services.AddSingleton<IOutboxSource>(sp => sp.GetRequiredService<OrderingDatabase>());

        // リクエスト（メッセージ）ごとの読み書きと、ワークフローの保存・読み込みの依存の実装（本番では DbContext と同じ Scoped）
        services.AddScoped<OrderingSession>();
        services.AddScoped<OrderStore>();

        // ワークフローごとの登録
        services.AddPlaceOrderWorkflow();
        services.AddAcknowledgeOrderWorkflow();   // 確認メール（OrderPlaced を受けて、コミットの後に動く）
        services.AddScoped<ApplyStockReservationWorkflow>(sp =>
        {
            var orders = sp.GetRequiredService<OrderStore>();
            return ApplyStockReservationImplementation.Create(
                findOrder: orders.FindAsync,
                saveResolvedOrder: orders.SaveResolvedAsync);
        });

        // 他のコンテキストのイベントを受け取るハンドラー（ルール15）
        services.AddScoped<IMessageHandler, StockReservedHandler>();
        services.AddScoped<IMessageHandler, StockReservationFailedHandler>();

        return services;
    }

    public static IEndpointRouteBuilder MapOrderingEndpoints(this IEndpointRouteBuilder app)
    {
        // HTTP の入口でするのは、DTO の変換・ワークフローの呼び出し・応答への変換だけ（ルール8）
        // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
        app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderWorkflow placeOrder) =>
        {
            var result = await placeOrder(form.ToUnvalidatedOrder());

            return result switch
            {
                Ok<IReadOnlyList<PlaceOrderEvent>> ok => Results.Accepted(value: ok.Value.Select(EventMapping.ToContract)),
                Err<PlaceOrderError> err => Results.BadRequest(EventMapping.ToDto(err.Error)),
                null => throw new UnreachableException(),
            };
        });

        return app;
    }
}
