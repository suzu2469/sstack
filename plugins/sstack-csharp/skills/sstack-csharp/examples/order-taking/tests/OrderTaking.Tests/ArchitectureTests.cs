using System.Reflection;
using Catalog.Contracts;
using Catalog.Domain.Common;
using Catalog.Infrastructure;
using Inventory.Contracts;
using Inventory.Domain.Common;
using Inventory.Infrastructure;
using Messaging;
using NetArchTest.Rules;
using Ordering.Contracts;
using Ordering.Domain.Common;
using Ordering.Infrastructure;
using SharedKernel;

namespace OrderTaking.Tests;

// ルール7・12・14・15の機械的なチェック（依存の向き）
//
//   SharedKernel      → どこにも依存しない
//   Messaging         → どのコンテキストにも依存しない（技術的な部品）
//   X.Domain          → SharedKernel だけ（フレームワーク、I/O、Messaging にも依存しない）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts、SharedKernel、Messaging だけ
//   Host              → 各コンテキストの Infrastructure と Messaging だけ
public class ArchitectureTests
{
    private static readonly Assembly SharedKernelAssembly = typeof(ValidationError).Assembly;
    private static readonly Assembly MessagingAssembly = typeof(OutboxMessage).Assembly;

    private static readonly Assembly OrderingDomain = typeof(Price).Assembly;
    private static readonly Assembly OrderingContracts = typeof(OrderPlacedDto).Assembly;
    private static readonly Assembly OrderingInfrastructure = typeof(OrderingModule).Assembly;
    private static readonly Assembly CatalogDomain = typeof(Product).Assembly;
    private static readonly Assembly CatalogContracts = typeof(ProductSummary).Assembly;
    private static readonly Assembly CatalogInfrastructure = typeof(CatalogModule).Assembly;
    private static readonly Assembly InventoryDomain = typeof(StockQuantity).Assembly;
    private static readonly Assembly InventoryContracts = typeof(StockReservedDto).Assembly;
    private static readonly Assembly InventoryInfrastructure = typeof(InventoryModule).Assembly;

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
    public void SharedKernelとMessagingはどのコンテキストにも依存しない()
    {
        AssertNoDependency(SharedKernelAssembly, FrameworksAndIo);
        AssertNoDependency(SharedKernelAssembly, "Ordering", "Catalog", "Inventory", "Messaging");
        AssertNoDependency(MessagingAssembly, "Ordering", "Catalog", "Inventory", "SharedKernel");
    }

    [Fact]
    public void DomainはフレームワークやIOやMessagingに依存しない()
    {
        foreach (var domain in new[] { OrderingDomain, CatalogDomain, InventoryDomain })
        {
            AssertNoDependency(domain, FrameworksAndIo);
            AssertNoDependency(domain, "Messaging");
        }
    }

    [Fact]
    public void Domainは他の層や他のコンテキストに依存しない()
    {
        AssertNoDependency(OrderingDomain, "Ordering.Contracts", "Ordering.Infrastructure", "Catalog", "Inventory");
        AssertNoDependency(CatalogDomain, "Catalog.Contracts", "Catalog.Infrastructure", "Ordering", "Inventory");
        AssertNoDependency(InventoryDomain, "Inventory.Contracts", "Inventory.Infrastructure", "Ordering", "Catalog");
    }

    [Fact]
    public void Contractsはどこにも依存しない()
    {
        AssertNoDependency(OrderingContracts, "Ordering.Domain", "Ordering.Infrastructure", "Catalog", "Inventory", "SharedKernel", "Messaging");
        AssertNoDependency(CatalogContracts, "Catalog.Domain", "Catalog.Infrastructure", "Ordering", "Inventory", "SharedKernel", "Messaging");
        AssertNoDependency(InventoryContracts, "Inventory.Domain", "Inventory.Infrastructure", "Ordering", "Catalog", "SharedKernel", "Messaging");
    }

    [Fact]
    public void Infrastructureは他のコンテキストのContractsにだけ依存する()
    {
        AssertNoDependency(OrderingInfrastructure, "Catalog.Domain", "Catalog.Infrastructure", "Inventory.Domain", "Inventory.Infrastructure");
        AssertNoDependency(CatalogInfrastructure, "Ordering", "Inventory");
        AssertNoDependency(InventoryInfrastructure, "Ordering.Domain", "Ordering.Infrastructure", "Catalog");
    }
}
