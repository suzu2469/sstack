using System.Reflection;
using Catalog.Contracts;
using Catalog.Infrastructure;
using NetArchTest.Rules;
using Ordering.Contracts;
using Ordering.Domain.Common;
using Ordering.Infrastructure;

namespace OrderTaking.Tests;

// ルール7・12・14の機械的なチェック（依存の向き）
//
//   X.Domain          → どこにも依存しない（フレームワークや I/O にも）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts だけ
//   Host              → 各コンテキストの Infrastructure だけ
public class ArchitectureTests
{
    private static readonly Assembly OrderingDomain = typeof(Price).Assembly;
    private static readonly Assembly OrderingContracts = typeof(OrderPlacedDto).Assembly;
    private static readonly Assembly OrderingInfrastructure = typeof(OrderingModule).Assembly;
    private static readonly Assembly CatalogContracts = typeof(ProductSummary).Assembly;
    private static readonly Assembly CatalogInfrastructure = typeof(CatalogModule).Assembly;

    private static void AssertNoDependency(Assembly assembly, params string[] namespaces)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(namespaces).GetResult();
        Assert.True(result.IsSuccessful,
            $"{assembly.GetName().Name} の違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void DomainはフレームワークやIOに依存しない() =>
        AssertNoDependency(OrderingDomain,
            "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Microsoft.Extensions.DependencyInjection",
            "System.Net.Http", "System.Data", "System.IO");

    [Fact]
    public void Domainは他の層や他のコンテキストに依存しない() =>
        AssertNoDependency(OrderingDomain,
            "Ordering.Contracts", "Ordering.Infrastructure", "Catalog");

    [Fact]
    public void Contractsはどこにも依存しない()
    {
        AssertNoDependency(OrderingContracts, "Ordering.Domain", "Ordering.Infrastructure", "Catalog");
        AssertNoDependency(CatalogContracts, "Catalog.Domain", "Catalog.Infrastructure", "Ordering");
    }

    [Fact]
    public void Infrastructureは他のコンテキストのContractsにだけ依存する()
    {
        AssertNoDependency(OrderingInfrastructure, "Catalog.Domain", "Catalog.Infrastructure");
        AssertNoDependency(CatalogInfrastructure, "Ordering");
    }
}
