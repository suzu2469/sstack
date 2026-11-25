using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderTaking.Api.Catalog;
using OrderTaking.Api.PlaceOrder;
using OrderTaking.Common;
using OrderTaking.PlaceOrder;

var builder = WebApplication.CreateBuilder(args);

// 合成ルート: コンテキストやワークフローごとの登録は拡張メソッドにまとめ、ここでは呼ぶだけにする（ルール7）
builder.Services.AddCatalog();
builder.Services.AddPlaceOrderWorkflow();

var app = builder.Build();

// カタログ: 読み取りと単純な CRUD（ワークフローなし）
app.MapCatalogEndpoints();

// 注文: 業務ルールのある処理なのでワークフロー
// I/O → 純粋なドメイン処理 → I/O の順に並べる
app.MapPost("/orders", async (OrderFormDto form, [FromServices] PlaceOrderWorkflow placeOrder) =>
{
    var result = await placeOrder(form.ToUnvalidatedOrder());

    return result switch
    {
        Ok<IReadOnlyList<PlaceOrderEvent>> ok => Results.Ok(ok.Value.Select(PlaceOrderEventDto.From)),
        Err<PlaceOrderError> err => Results.BadRequest(PlaceOrderErrorDto.From(err.Error)),
        null => throw new UnreachableException(),
    };
});

app.Run();

// 統合テストから WebApplicationFactory<Program> で参照できるようにする
public partial class Program { }
