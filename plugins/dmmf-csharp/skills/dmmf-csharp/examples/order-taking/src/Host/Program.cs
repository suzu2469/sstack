using Catalog.Infrastructure;
using Ordering.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// 各コンテキストの登録を呼ぶだけ。何がどの実装につながっているかは各コンテキストの Infrastructure にある
builder.Services.AddCatalog();
builder.Services.AddOrdering();

var app = builder.Build();

app.MapCatalogEndpoints();  // カタログ: 読み取りと単純な CRUD（ワークフローなし）
app.MapOrderingEndpoints(); // 注文: ワークフロー

app.Run();

// 統合テストから WebApplicationFactory<Program> で参照できるようにする
public partial class Program { }
