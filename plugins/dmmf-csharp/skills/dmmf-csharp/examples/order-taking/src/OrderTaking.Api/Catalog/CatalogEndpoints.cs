using Microsoft.AspNetCore.Mvc;
using OrderTaking.Catalog;

namespace OrderTaking.Api.Catalog;

// カタログ コンテキストの登録とエンドポイント。
// 読み取りと単純な CRUD はワークフローにせず、エンドポイントから直接呼ぶ（ルール11）。
public static class CatalogEndpoints
{
    public static IServiceCollection AddCatalog(this IServiceCollection services)
    {
        services.AddSingleton<ProductStore>(); // 本番では DbContext（Scoped）
        services.AddScoped<ProductQueries>();
        services.AddScoped<ProductCommands>();
        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/products", ([FromServices] ProductQueries products) =>
            Results.Ok(products.List()));

        app.MapGet("/products/{code}", (string code, [FromServices] ProductQueries products) =>
            products.FindByCode(code) is { } product ? Results.Ok(product) : Results.NotFound());

        app.MapPut("/products", (UpsertProductRequest request, [FromServices] ProductCommands commands) =>
        {
            var errors = commands.Upsert(request);
            return errors.Count == 0 ? Results.NoContent() : Results.BadRequest(errors);
        });

        return app;
    }
}
