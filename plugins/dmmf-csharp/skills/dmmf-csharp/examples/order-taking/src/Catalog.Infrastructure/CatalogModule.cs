using Catalog.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Infrastructure;

// カタログ コンテキストの入口。Host はこの2つを呼ぶだけにする。
public static class CatalogModule
{
    public static IServiceCollection AddCatalog(this IServiceCollection services)
    {
        services.AddSingleton<ProductStore>(); // 本番では DbContext（Scoped）
        services.AddScoped<ICatalogQueries, ProductQueries>(); // 他のコンテキストには Contracts のインターフェースで公開する
        services.AddScoped<ProductCommands>();
        return services;
    }

    // 読み取りと単純な CRUD はワークフローにせず、エンドポイントから直接呼ぶ（ルール11）
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/products", ([FromServices] ICatalogQueries products) =>
            Results.Ok(products.List()));

        app.MapGet("/products/{code}", (string code, [FromServices] ICatalogQueries products) =>
            products.FindByCode(code) is { } product ? Results.Ok(product) : Results.NotFound());

        app.MapPut("/products", (UpsertProductRequest request, [FromServices] ProductCommands commands) =>
        {
            var errors = commands.Upsert(request);
            return errors.Count == 0 ? Results.NoContent() : Results.BadRequest(errors);
        });

        return app;
    }
}
