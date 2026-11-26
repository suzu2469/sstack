using System.Diagnostics;
using Catalog.Contracts;
using Catalog.Domain.QuotePrice;
using Catalog.Domain.RegisterProduct;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel;

namespace Catalog.Infrastructure;

// カタログ コンテキストの入口。Host はこの2つを呼ぶだけにする。
public static class CatalogModule
{
    public static IServiceCollection AddCatalog(this IServiceCollection services)
    {
        services.AddSingleton<ProductStore>(); // 本番では DbContext（Scoped）

        // 薄いクエリ。他のコンテキストには Contracts のインターフェースで公開する
        services.AddScoped<ProductQueries>();
        services.AddScoped<ICatalogQueries>(sp => sp.GetRequiredService<ProductQueries>());

        // コマンドのワークフロー
        services.AddScoped<RegisterProductWorkflow>(sp =>
        {
            var store = sp.GetRequiredService<ProductStore>();
            return RegisterProductImplementation.Create(
                productCodeExists: code => store.Find(code.Value) is not null);
        });

        // クエリのワークフロー
        services.AddScoped<QuotePriceWorkflow>(sp =>
        {
            var store = sp.GetRequiredService<ProductStore>();
            return QuotePriceImplementation.Create(
                findProduct: code => store.Find(code.Value) is { } record ? ProductMapping.ToDomain(record) : null);
        });

        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        // 薄いクエリ: ワークフローにせず直接返す。ただし Actor を渡してポリシーを必ず通す
        app.MapGet("/products", (HttpRequest request, [FromServices] ProductQueries products) =>
            Results.Ok(products.ListFor(ActorResolver.FromRequest(request))));

        app.MapGet("/products/{code}", (string code, HttpRequest request, [FromServices] ProductQueries products) =>
            products.FindFor(ActorResolver.FromRequest(request), code) is { } product
                ? Results.Ok(product)
                : Results.NotFound());

        // コマンドのワークフロー: 読み込み → 純粋な処理 → 書き込み
        app.MapPost("/products", (
            RegisterProductRequest body,
            HttpRequest request,
            [FromServices] RegisterProductWorkflow registerProduct,
            [FromServices] ProductStore store) =>
        {
            var command = new RegisterProductCommand(ActorResolver.FromRequest(request), body.ToUnvalidated());

            return registerProduct(command) switch
            {
                Ok<ProductRegistered> ok => Save(store, ok.Value),
                Err<RegisterProductError> err => ToErrorResult(err.Error),
                null => throw new UnreachableException(),
            };
        });

        // クエリのワークフロー: 状態は変えないが、検証・可視性・割引のルールがある
        app.MapPost("/products/quote", (
            QuoteRequest body,
            HttpRequest request,
            [FromServices] QuotePriceWorkflow quotePrice) =>
            quotePrice(new QuotePriceQuery(ActorResolver.FromRequest(request), body.ToUnvalidated())) switch
            {
                Ok<PriceQuote> ok => Results.Ok(PriceQuoteDto.From(ok.Value)),
                Err<QuotePriceError> err => ToErrorResult(err.Error),
                null => throw new UnreachableException(),
            });

        return app;
    }

    // 保存はワークフローの外（Infrastructure）で、ワークフローが返したイベントを受けて行う
    private static IResult Save(ProductStore store, ProductRegistered registered)
    {
        store.Save(ProductMapping.ToRecord(registered.Product));
        return Results.Created($"/products/{registered.Product.Code.Value}", ProductMapping.ToContract(registered));
    }

    private static IResult ToErrorResult(RegisterProductError error) => error switch
    {
        NotAuthorized e => Results.Json(new CatalogErrorDto("NotAuthorized", e.Reason, null), statusCode: StatusCodes.Status403Forbidden),
        ValidationError e => Results.BadRequest(new CatalogErrorDto("ValidationError", e.Message, e.FieldName)),
        DuplicateProductCode e => Results.Conflict(new CatalogErrorDto("DuplicateProductCode", $"製品コード {e.ProductCode} は登録済みです", "ProductCode")),
        null => throw new UnreachableException(),
    };

    private static IResult ToErrorResult(QuotePriceError error) => error switch
    {
        ValidationError e => Results.BadRequest(new CatalogErrorDto("ValidationError", e.Message, e.FieldName)),
        ProductNotFound e => Results.NotFound(new CatalogErrorDto("ProductNotFound", $"製品 {e.ProductCode} が見つかりません", "ProductCode")),
        null => throw new UnreachableException(),
    };
}
