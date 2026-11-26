module OrderTaking.Tests.ArchitectureTests

open System
open System.Reflection
open Xunit
open NetArchTest.Rules

// ルール7・12・14の機械的なチェック（依存の向き）
//
//   SharedKernel      → どこにも依存しない
//   X.Domain          → SharedKernel だけ（フレームワークや I/O にも依存しない。FsToolkit などの純粋なライブラリは可）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts、SharedKernel だけ
//   Host              → 各コンテキストの Infrastructure だけ

let private sharedKernel = typeof<SharedKernel.ValidationError>.Assembly
let private orderingDomain = typeof<Ordering.Domain.Common.Price>.Assembly
let private orderingContracts = typeof<Ordering.Contracts.OrderPlacedDto>.Assembly
let private orderingInfrastructure = typeof<Ordering.Infrastructure.OrderingModule.OrderingServices>.Assembly
let private catalogDomain = typeof<Catalog.Domain.Common.Product>.Assembly
let private catalogContracts = typeof<Catalog.Contracts.ProductSummary>.Assembly
let private catalogInfrastructure = typeof<Catalog.Infrastructure.ProductStore>.Assembly

let private frameworksAndIo =
    [ "Microsoft.AspNetCore"
      "Microsoft.EntityFrameworkCore"
      "System.Net.Http"
      "System.Data"
      "System.IO" ]

let private assertNoDependency (assembly: Assembly) (namespaces: string list) =
    let result =
        Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(List.toArray namespaces).GetResult()

    let failing =
        if isNull result.FailingTypeNames then "" else String.Join(", ", result.FailingTypeNames)

    Assert.True(result.IsSuccessful, $"{assembly.GetName().Name} の違反している型: {failing}")

[<Fact>]
let ``SharedKernelはどこにも依存しない`` () =
    assertNoDependency sharedKernel frameworksAndIo
    assertNoDependency sharedKernel [ "Ordering"; "Catalog" ]

[<Fact>]
let ``DomainはフレームワークやIOに依存しない`` () =
    assertNoDependency orderingDomain frameworksAndIo
    assertNoDependency catalogDomain frameworksAndIo

[<Fact>]
let ``Domainは他の層や他のコンテキストに依存しない`` () =
    assertNoDependency orderingDomain [ "Ordering.Contracts"; "Ordering.Infrastructure"; "Catalog" ]
    assertNoDependency catalogDomain [ "Catalog.Contracts"; "Catalog.Infrastructure"; "Ordering" ]

[<Fact>]
let ``Contractsはどこにも依存しない`` () =
    assertNoDependency orderingContracts [ "Ordering.Domain"; "Ordering.Infrastructure"; "Catalog"; "SharedKernel" ]
    assertNoDependency catalogContracts [ "Catalog.Domain"; "Catalog.Infrastructure"; "Ordering"; "SharedKernel" ]

[<Fact>]
let ``Infrastructureは他のコンテキストのContractsにだけ依存する`` () =
    assertNoDependency orderingInfrastructure [ "Catalog.Domain"; "Catalog.Infrastructure" ]
    assertNoDependency catalogInfrastructure [ "Ordering" ]
