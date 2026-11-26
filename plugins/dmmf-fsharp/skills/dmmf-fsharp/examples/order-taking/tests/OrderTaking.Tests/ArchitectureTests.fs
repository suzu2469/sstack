module OrderTaking.Tests.ArchitectureTests

open System
open System.Reflection
open Xunit
open NetArchTest.Rules

// ルール7・12・14・15の機械的なチェック（依存の向き）
//
//   SharedKernel      → どこにも依存しない
//   Messaging         → どのコンテキストにも依存しない（技術的な部品）
//   X.Domain          → SharedKernel だけ（フレームワーク、I/O、Messaging にも依存しない。FsToolkit などの純粋なライブラリは可）
//   X.Contracts       → どこにも依存しない
//   X.Infrastructure  → 自分の Domain と Contracts、他のコンテキストの Contracts、SharedKernel、Messaging だけ
//   Host              → 各コンテキストの Infrastructure と Messaging だけ

let private sharedKernel = typeof<SharedKernel.ValidationError>.Assembly
let private messaging = typeof<Messaging.OutboxMessage>.Assembly

let private orderingDomain = typeof<Ordering.Domain.Common.Price>.Assembly
let private orderingContracts = typeof<Ordering.Contracts.OrderPlacedDto>.Assembly
let private orderingInfrastructure = typeof<Ordering.Infrastructure.OrderingModule.OrderingServices>.Assembly
let private catalogDomain = typeof<Catalog.Domain.Common.Product>.Assembly
let private catalogContracts = typeof<Catalog.Contracts.ProductSummary>.Assembly
let private catalogInfrastructure = typeof<Catalog.Infrastructure.ProductStore>.Assembly
let private inventoryDomain = typeof<Inventory.Domain.Common.StockQuantity>.Assembly
let private inventoryContracts = typeof<Inventory.Contracts.StockReservedDto>.Assembly
let private inventoryInfrastructure = typeof<Inventory.Infrastructure.InventoryDatabase>.Assembly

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
let ``SharedKernelとMessagingはどのコンテキストにも依存しない`` () =
    assertNoDependency sharedKernel frameworksAndIo
    assertNoDependency sharedKernel [ "Ordering"; "Catalog"; "Inventory"; "Messaging" ]
    assertNoDependency messaging [ "Ordering"; "Catalog"; "Inventory"; "SharedKernel" ]

[<Fact>]
let ``DomainはフレームワークやIOやMessagingに依存しない`` () =
    for domain in [ orderingDomain; catalogDomain; inventoryDomain ] do
        assertNoDependency domain frameworksAndIo
        assertNoDependency domain [ "Messaging" ]

[<Fact>]
let ``Domainは他の層や他のコンテキストに依存しない`` () =
    assertNoDependency orderingDomain [ "Ordering.Contracts"; "Ordering.Infrastructure"; "Catalog"; "Inventory" ]
    assertNoDependency catalogDomain [ "Catalog.Contracts"; "Catalog.Infrastructure"; "Ordering"; "Inventory" ]
    assertNoDependency inventoryDomain [ "Inventory.Contracts"; "Inventory.Infrastructure"; "Ordering"; "Catalog" ]

[<Fact>]
let ``Contractsはどこにも依存しない`` () =
    assertNoDependency
        orderingContracts
        [ "Ordering.Domain"; "Ordering.Infrastructure"; "Catalog"; "Inventory"; "SharedKernel"; "Messaging" ]

    assertNoDependency
        catalogContracts
        [ "Catalog.Domain"; "Catalog.Infrastructure"; "Ordering"; "Inventory"; "SharedKernel"; "Messaging" ]

    assertNoDependency
        inventoryContracts
        [ "Inventory.Domain"; "Inventory.Infrastructure"; "Ordering"; "Catalog"; "SharedKernel"; "Messaging" ]

[<Fact>]
let ``Infrastructureは他のコンテキストのContractsにだけ依存する`` () =
    assertNoDependency
        orderingInfrastructure
        [ "Catalog.Domain"; "Catalog.Infrastructure"; "Inventory.Domain"; "Inventory.Infrastructure" ]

    assertNoDependency catalogInfrastructure [ "Ordering"; "Inventory" ]
    assertNoDependency inventoryInfrastructure [ "Ordering.Domain"; "Ordering.Infrastructure"; "Catalog" ]
