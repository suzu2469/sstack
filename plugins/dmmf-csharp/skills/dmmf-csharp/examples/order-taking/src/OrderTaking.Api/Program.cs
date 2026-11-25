using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderTaking.Api.PlaceOrder;
using OrderTaking.Common;
using OrderTaking.PlaceOrder;

var builder = WebApplication.CreateBuilder(args);

// 合成ルート: ワークフローごとの登録は拡張メソッドにまとめ、ここでは呼ぶだけにする（ルール7）
builder.Services.AddPlaceOrderWorkflow();

var app = builder.Build();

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
