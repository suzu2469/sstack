module OrderTaking.Tests.ArchitectureTests

open System
open Xunit
open NetArchTest.Rules
open OrderTaking.Common

// ルール7の機械的なチェック: ドメインはインフラやフレームワークに依存しない
let private domainAssembly = typeof<ValidationError>.Assembly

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
