using System.Reflection;
using NetArchTest.Rules;
using OrderTaking.Catalog;
using OrderTaking.Common;

namespace OrderTaking.Tests;

// ルール7・12の機械的なチェック
// - ドメインはインフラやフレームワークに依存しない
// - コンテキスト同士（注文とカタログ）は互いに依存しない。つなぐのは API 層の腐敗防止層だけ
public class ArchitectureTests
{
    private static readonly Assembly DomainAssembly = typeof(Price).Assembly;
    private static readonly Assembly CatalogAssembly = typeof(ProductQueries).Assembly;

    [Fact]
    public void ドメインはWebやDBやファイルIOに依存しない()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.Extensions.DependencyInjection",
                "System.Net.Http",
                "System.Data",
                "System.IO")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ドメインはApiプロジェクトに依存しない()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOn("OrderTaking.Api")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void 注文のドメインはカタログに依存しない()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOn("OrderTaking.Catalog")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void カタログは注文のドメインに依存しない()
    {
        var result = Types.InAssembly(CatalogAssembly)
            .ShouldNot()
            .HaveDependencyOnAny("OrderTaking.PlaceOrder", "OrderTaking.Common")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
