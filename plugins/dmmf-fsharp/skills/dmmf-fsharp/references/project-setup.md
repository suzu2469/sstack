# プロジェクト設定

ルールをコンパイラとテストで強制するための設定。プロジェクトに未導入なら追加を提案する。
実物は `examples/order-taking/` にある。

## Directory.Build.props（ソリューションのルート）

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <!-- パターンマッチの網羅漏れをエラーにする -->
    <WarningsAsErrors>$(WarningsAsErrors);FS0025</WarningsAsErrors>
    <!-- 使っていない変数・値を警告する -->
    <OtherFlags>$(OtherFlags) --warnon:1182</OtherFlags>
  </PropertyGroup>
</Project>
```

## Result の合成

ドメインのプロジェクトに FsToolkit.ErrorHandling を追加する（バージョンは導入時に最新を確認する）。

```xml
<PackageReference Include="FsToolkit.ErrorHandling" Version="4.18.0" />
```

## 禁止 API について

C# 用の BannedApiAnalyzers は F# では動かない。代わりに次を組み合わせる。
- このプラグインの編集時の簡易チェック（`DateTime.Now`、`printfn`、`mutable` などを検出）
- 下のアーキテクチャテスト（アセンブリ単位の依存を検査）
- 必要なら F# 用のアナライザー（FSharp.Analyzers.SDK）や FSharpLint で独自ルールを追加する

## アーキテクチャテスト（NetArchTest.Rules）

```fsharp
[<Fact>]
let ``ドメインはWebやDBやファイルIOに依存しない`` () =
    let result =
        Types.InAssembly(typeof<SomeDomainType>.Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "System.Net.Http", "System.IO")
            .GetResult()
    Assert.True(result.IsSuccessful)
```
