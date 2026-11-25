using System.Diagnostics;
using OrderTaking.Api.PlaceOrder;
using OrderTaking.Common;
using OrderTaking.PlaceOrder;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// 合成ルート: ワークフローに依存（I/O）を渡してここで組み立てる（ルール7）
PlaceOrderWorkflow placeOrder = Workflow.Create(
    checkProductCodeExists: FakeProductCatalog.Exists,
    checkAddressExists: FakeAddressService.Check,
    getProductPrice: FakeProductCatalog.GetPrice,
    createAcknowledgmentLetter: order => new HtmlString($"<p>ご注文 {order.OrderId.Value} を承りました。</p>"),
    sendAcknowledgment: FakeEmailService.Send);

// I/O → 純粋なドメイン処理 → I/O の順に並べる
app.MapPost("/orders", async (OrderFormDto form) =>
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
