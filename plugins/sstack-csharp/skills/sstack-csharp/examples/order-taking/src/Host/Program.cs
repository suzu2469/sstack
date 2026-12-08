using Catalog.Infrastructure;
using Inventory.Infrastructure;
using Messaging;
using Ordering.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// 各コンテキストの登録を呼ぶだけ。何がどの実装につながっているかは各コンテキストの Infrastructure にある
builder.Services.AddMessaging();   // アウトボックスの配信（ルール15）
builder.Services.AddCatalog();
builder.Services.AddOrdering();
builder.Services.AddInventory();   // HTTP の入口はなく、注文のイベントを受けて動く

var app = builder.Build();

app.MapCatalogEndpoints();  // カタログ: 製品の登録・見積もり（ワークフロー）と、製品一覧（ポリシーを通す薄いクエリ）
app.MapOrderingEndpoints(); // 注文: ワークフロー

app.Run();

// 統合テストから WebApplicationFactory<Program> で参照できるようにする
public partial class Program { }
