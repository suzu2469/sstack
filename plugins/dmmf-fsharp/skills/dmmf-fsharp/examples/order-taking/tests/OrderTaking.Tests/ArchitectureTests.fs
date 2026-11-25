module OrderTaking.Tests.ArchitectureTests

open System
open Xunit
open NetArchTest.Rules
open OrderTaking.Common
open OrderTaking.Catalog

// ルール7・12の機械的なチェック
// - ドメインはインフラやフレームワークに依存しない
// - コンテキスト同士（注文とカタログ）は互いに依存しない。つなぐのは API 層の腐敗防止層だけ
let private domainAssembly = typeof<ValidationError>.Assembly
let private catalogAssembly = typeof<ProductStore>.Assembly

let private assertSuccess (result: TestResult) =
    let failing =
        if isNull result.FailingTypeNames then "" else String.Join(", ", result.FailingTypeNames)

    Assert.True(result.IsSuccessful, $"違反している型: {failing}")

[<Fact>]
let ``ドメインはWebやDBやファイルIOに依存しない`` () =
    Types
        .InAssembly(domainAssembly)
        .ShouldNot()
        .HaveDependencyOnAny(
            "Microsoft.AspNetCore",
            "Microsoft.EntityFrameworkCore",
            "System.Net.Http",
            "System.Data",
            "System.IO"
        )
        .GetResult()
    |> assertSuccess

[<Fact>]
let ``ドメインはApiプロジェクトに依存しない`` () =
    Types.InAssembly(domainAssembly).ShouldNot().HaveDependencyOn("OrderTaking.Api").GetResult()
    |> assertSuccess

[<Fact>]
let ``注文のドメインはカタログに依存しない`` () =
    Types.InAssembly(domainAssembly).ShouldNot().HaveDependencyOn("OrderTaking.Catalog").GetResult()
    |> assertSuccess

[<Fact>]
let ``カタログは注文のドメインに依存しない`` () =
    Types
        .InAssembly(catalogAssembly)
        .ShouldNot()
        .HaveDependencyOnAny("OrderTaking.PlaceOrder", "OrderTaking.Common")
        .GetResult()
    |> assertSuccess
