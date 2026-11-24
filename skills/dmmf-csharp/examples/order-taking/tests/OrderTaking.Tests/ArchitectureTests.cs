using System.Reflection;
using NetArchTest.Rules;
using OrderTaking.Common;

namespace OrderTaking.Tests;

// ルール7の機械的なチェック: ドメインはインフラやフレームワークに依存しない
public class ArchitectureTests
{
    private static readonly Assembly DomainAssembly = typeof(Price).Assembly;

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
}
