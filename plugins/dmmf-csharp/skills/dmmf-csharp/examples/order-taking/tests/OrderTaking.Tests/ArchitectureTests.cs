using System.Reflection;
using Catalog.Contracts;
using Catalog.Domain.Common;
using Catalog.Infrastructure;
using NetArchTest.Rules;
using Ordering.Contracts;
using Ordering.Domain.Common;
using Ordering.Infrastructure;
using SharedKernel;

namespace OrderTaking.Tests;

// ルール7・12・14の機械的なチェック（依存の向き）
//
//   SharedKernel      → どこにも依存しない
//   X.Domain          → SharedKernel だけ（フレームワークや I/O にも依存しない）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts、SharedKernel だけ
//   Host              → 各コンテキストの Infrastructure だけ
public class ArchitectureTests
{
    private static readonly Assembly SharedKernelAssembly = typeof(ValidationError).Assembly;
    private static readonly Assembly OrderingDomain = typeof(Price).Assembly;
    private static readonly Assembly OrderingContracts = typeof(OrderPlacedDto).Assembly;
    private static readonly Assembly OrderingInfrastructure = typeof(OrderingModule).Assembly;
    private static readonly Assembly CatalogDomain = typeof(Product).Assembly;
    private static readonly Assembly CatalogContracts = typeof(ProductSummary).Assembly;
    private static readonly Assembly CatalogInfrastructure = typeof(CatalogModule).Assembly;

    private static readonly string[] FrameworksAndIo =
    [
        "Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "Microsoft.Extensions.DependencyInjection",
        "System.Net.Http", "System.Data", "System.IO",
    ];

    private static void AssertNoDependency(Assembly assembly, params string[] namespaces)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(namespaces).GetResult();
        Assert.True(result.IsSuccessful,
            $"{assembly.GetName().Name} の違反している型: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void SharedKernelはどこにも依存しない()
    {
        AssertNoDependency(SharedKernelAssembly, FrameworksAndIo);
        AssertNoDependency(SharedKernelAssembly, "Ordering", "Catalog");
    }

    [Fact]
    public void DomainはフレームワークやIOに依存しない()
    {
        AssertNoDependency(OrderingDomain, FrameworksAndIo);
        AssertNoDependency(CatalogDomain, FrameworksAndIo);
    }

    [Fact]
    public void Domainは他の層や他のコンテキストに依存しない()
    {
        AssertNoDependency(OrderingDomain, "Ordering.Contracts", "Ordering.Infrastructure", "Catalog");
        AssertNoDependency(CatalogDomain, "Catalog.Contracts", "Catalog.Infrastructure", "Ordering");
    }

    [Fact]
    public void Contractsはどこにも依存しない()
    {
        AssertNoDependency(OrderingContracts, "Ordering.Domain", "Ordering.Infrastructure", "Catalog", "SharedKernel");
        AssertNoDependency(CatalogContracts, "Catalog.Domain", "Catalog.Infrastructure", "Ordering", "SharedKernel");
    }

    [Fact]
    public void Infrastructureは他のコンテキストのContractsにだけ依存する()
    {
        AssertNoDependency(OrderingInfrastructure, "Catalog.Domain", "Catalog.Infrastructure");
        AssertNoDependency(CatalogInfrastructure, "Ordering");
    }
}
