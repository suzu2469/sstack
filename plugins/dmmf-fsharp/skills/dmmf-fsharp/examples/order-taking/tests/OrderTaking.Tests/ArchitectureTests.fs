module OrderTaking.Tests.ArchitectureTests

open System
open System.Reflection
open Xunit
open NetArchTest.Rules

// ルール7・12・14の機械的なチェック（依存の向き）
//
//   X.Domain          → どこにも依存しない（フレームワークや I/O にも）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts だけ
//   Host              → 各コンテキストの Infrastructure だけ

let private orderingDomain = typeof<Ordering.Domain.Common.ValidationError>.Assembly
let private orderingContracts = typeof<Ordering.Contracts.OrderPlacedDto>.Assembly
let private orderingInfrastructure = typeof<Ordering.Infrastructure.OrderingModule.OrderingServices>.Assembly
let private catalogContracts = typeof<Catalog.Contracts.ProductSummary>.Assembly
let private catalogInfrastructure = typeof<Catalog.Infrastructure.ProductStore>.Assembly

let private assertNoDependency (assembly: Assembly) (namespaces: string list) =
    let result =
        Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(List.toArray namespaces).GetResult()

    let failing =
        if isNull result.FailingTypeNames then "" else String.Join(", ", result.FailingTypeNames)

    Assert.True(result.IsSuccessful, $"{assembly.GetName().Name} の違反している型: {failing}")

[<Fact>]
let ``DomainはフレームワークやIOに依存しない`` () =
    assertNoDependency
        orderingDomain
        [ "Microsoft.AspNetCore"
          "Microsoft.EntityFrameworkCore"
          "System.Net.Http"
          "System.Data"
          "System.IO" ]

[<Fact>]
let ``Domainは他の層や他のコンテキストに依存しない`` () =
    assertNoDependency orderingDomain [ "Ordering.Contracts"; "Ordering.Infrastructure"; "Catalog" ]

[<Fact>]
let ``Contractsはどこにも依存しない`` () =
    assertNoDependency orderingContracts [ "Ordering.Domain"; "Ordering.Infrastructure"; "Catalog" ]
    assertNoDependency catalogContracts [ "Catalog.Domain"; "Catalog.Infrastructure"; "Ordering" ]

[<Fact>]
let ``Infrastructureは他のコンテキストのContractsにだけ依存する`` () =
    assertNoDependency orderingInfrastructure [ "Catalog.Domain"; "Catalog.Infrastructure" ]
    assertNoDependency catalogInfrastructure [ "Ordering" ]
