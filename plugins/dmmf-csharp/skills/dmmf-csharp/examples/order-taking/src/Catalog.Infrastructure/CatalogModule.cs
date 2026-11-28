using System.Diagnostics;
using Catalog.Contracts;
using Catalog.Domain.Common;
using Catalog.Domain.Queries;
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
        services.AddScoped<ProductStorage>();   // ワークフローと薄いクエリの依存の実装

        // 薄いクエリ（ドメインの関数に読み込みを渡したもの）
        services.AddScoped<ListVisibleProducts>(sp => ProductQueries.ListVisible(sp.GetRequiredService<ProductStorage>().LoadAll));
        services.AddScoped<FindVisibleProduct>(sp => ProductQueries.FindVisible(sp.GetRequiredService<ProductStorage>().Load));
        services.AddScoped<FindOrderableProduct>(sp => ProductQueries.FindOrderable(sp.GetRequiredService<ProductStorage>().Load));

        // 他のコンテキストには Contracts のインターフェースで公開する
        services.AddScoped<ICatalogQueries, CatalogQueries>();

        // コマンドのワークフロー
        services.AddScoped<RegisterProductWorkflow>(sp =>
        {
            var products = sp.GetRequiredService<ProductStorage>();
            return RegisterProductImplementation.Create(
                productCodeExists: products.Exists,
                saveProduct: products.SaveAsync);
        });

        // クエリのワークフロー
        services.AddScoped<QuotePriceWorkflow>(sp =>
            QuotePriceImplementation.Create(findProduct: sp.GetRequiredService<ProductStorage>().Load));

        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        // HTTP の入口でするのは、DTO の変換・ワークフローやクエリの呼び出し・応答への変換だけ（ルール8）

        // 薄いクエリ: 見てよいものの絞り込みはドメインの関数が行う（ルール11）
        app.MapGet("/products", (HttpRequest request, [FromServices] ListVisibleProducts listProducts) =>
            Results.Ok(listProducts(ActorResolver.FromRequest(request)).Select(ProductListItemDto.From).ToList()));

        app.MapGet("/products/{code}", (string code, HttpRequest request, [FromServices] FindVisibleProduct findProduct) =>
            CatalogProductCode.Create("ProductCode", code) is Ok<CatalogProductCode> productCode
            && findProduct(ActorResolver.FromRequest(request), productCode.Value) is { } product
                ? Results.Ok(ProductListItemDto.From(product))
                : Results.NotFound());

        // コマンドのワークフロー: 読み込み → 判断 → 保存 までをワークフローが行う
        app.MapPost("/products", async (
            RegisterProductRequest body,
            HttpRequest request,
            [FromServices] RegisterProductWorkflow registerProduct) =>
        {
            var command = new RegisterProductCommand(ActorResolver.FromRequest(request), body.ToUnvalidated());
            var result = await registerProduct(command);

            return result switch
            {
                Ok<ProductRegistered> ok => Results.Created(
                    $"/products/{ok.Value.Product.Code.Value}", ProductMapping.ToContract(ok.Value)),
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
