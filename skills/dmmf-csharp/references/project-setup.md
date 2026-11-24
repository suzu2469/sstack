# プロジェクト設定

ルールをコンパイラとテストで強制するための設定。プロジェクトに未導入なら追加を提案する。
実物は `examples/order-taking/` にある。

## Directory.Build.props（ソリューションのルート）

```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

## .editorconfig

```ini
[*.cs]
dotnet_diagnostic.CS8509.severity = error   # switch 式の網羅漏れ
dotnet_diagnostic.CS8655.severity = error   # switch 式が null を網羅していない
dotnet_diagnostic.RS0030.severity = error   # 禁止 API の使用
```

## 禁止 API（ドメインプロジェクトだけ）

ドメインの csproj に追加:

```xml
<ItemGroup>
  <PackageReference Include="Microsoft.CodeAnalysis.BannedApiAnalyzers" Version="4.14.0" PrivateAssets="all" />
  <AdditionalFiles Include="BannedSymbols.txt" />
</ItemGroup>
```

`BannedSymbols.txt` の例（`種類:シンボル;メッセージ`）:

```
P:System.DateTime.Now;ドメインで現在時刻を直接取得しない。値か関数を引数で渡す
P:System.DateTime.UtcNow;ドメインで現在時刻を直接取得しない。値か関数を引数で渡す
P:System.DateTimeOffset.Now;ドメインで現在時刻を直接取得しない。値か関数を引数で渡す
P:System.DateTimeOffset.UtcNow;ドメインで現在時刻を直接取得しない。値か関数を引数で渡す
M:System.Guid.NewGuid;ドメインで ID を直接生成しない。関数を引数で渡す
T:System.Random;ドメインで乱数を直接使わない。関数を引数で渡す
T:System.Console;ドメインで入出力しない
T:System.IO.File;ドメインで入出力しない
T:System.Net.Http.HttpClient;ドメインで通信しない。依存は関数として引数で渡す
```

## アーキテクチャテスト（NetArchTest.Rules）

```csharp
[Fact]
public void ドメインはWebやDBやファイルIOに依存しない()
{
    var result = Types.InAssembly(typeof(SomeDomainType).Assembly)
        .ShouldNot()
        .HaveDependencyOnAny("Microsoft.AspNetCore", "Microsoft.EntityFrameworkCore", "System.Net.Http", "System.IO")
        .GetResult();
    Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
}
```

パッケージのバージョンは導入時に最新を確認する。
