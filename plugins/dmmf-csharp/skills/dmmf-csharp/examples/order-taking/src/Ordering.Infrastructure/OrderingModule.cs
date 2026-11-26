using System.Diagnostics;
using Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.PlaceOrder;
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

        // ワークフローごとの登録
        services.AddPlaceOrderWorkflow();
        services.AddScoped<ApplyStockReservationWorkflow>(_ => ApplyStockReservationImplementation.Create());

        // 他のコンテキストのイベントを受け取るハンドラー（ルール15）
        services.AddScoped<IMessageHandler, StockReservedHandler>();
        services.AddScoped<IMessageHandler, StockReservationFailedHandler>();

        return services;
    }

    public static IEndpointRouteBuilder MapOrderingEndpoints(this IEndpointRouteBuilder app)
    {
        // 業務ルールのある処理なのでワークフロー（ルール11）
        // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
        app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderService placeOrder) =>
        {
            var result = await placeOrder.ExecuteAsync(form.ToUnvalidatedOrder());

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
