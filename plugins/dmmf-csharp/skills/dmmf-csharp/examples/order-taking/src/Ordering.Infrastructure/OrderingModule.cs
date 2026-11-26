using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using Ordering.Infrastructure.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure;

// 注文コンテキストの入口。Host はこの2つを呼ぶだけにする。
public static class OrderingModule
{
    // ワークフローごとの登録（AddPlaceOrderWorkflow など）をまとめて呼ぶ
    public static IServiceCollection AddOrdering(this IServiceCollection services)
    {
        services.AddPlaceOrderWorkflow();
        return services;
    }

    public static IEndpointRouteBuilder MapOrderingEndpoints(this IEndpointRouteBuilder app)
    {
        // 業務ルールのある処理なのでワークフロー（ルール11）
        // I/O → 純粋なドメイン処理 → I/O の順に並べる
        app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderWorkflow placeOrder) =>
        {
            var result = await placeOrder(form.ToUnvalidatedOrder());

            return result switch
            {
                Ok<IReadOnlyList<PlaceOrderEvent>> ok => Results.Ok(ok.Value.Select(EventMapping.ToContract)),
                Err<PlaceOrderError> err => Results.BadRequest(EventMapping.ToDto(err.Error)),
                null => throw new UnreachableException(),
            };
        });

        return app;
    }
}
