using System.Diagnostics;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.AcknowledgeOrder;

// 読み込み → 判断 → 送信 → 保存
public static class AcknowledgeOrderImplementation
{
    public static AcknowledgeOrderWorkflow Create(
        FindOrder findOrder,
        WasAcknowledged wasAcknowledged,
        CreateOrderAcknowledgmentLetter createLetter,
        SendOrderAcknowledgment sendAcknowledgment,
        SaveAcknowledgment saveAcknowledgment) =>
        async command =>
        {
            var state = await findOrder(command.OrderId);
            if (!state.HasValue)
                return new Err<OrderNotFound>(new OrderNotFound(command.OrderId));

            // 業務ルール: 確認メールは注文ごとに1回だけ送る
            if (await wasAcknowledged(command.OrderId))
                return new Ok<AcknowledgeOrderResult>(new AlreadyAcknowledged());

            // 確定・取り消しのどの状態でも、受け付けた注文の確認メールは送る
            var order = PricedOrderOf(state.GetValueOrDefault());
            var sendResult = await sendAcknowledgment(
                new OrderAcknowledgment(order.CustomerInfo.EmailAddress, createLetter(order)));

            // switch 文ではケースを網羅しても「すべてのパスで値を返さない」と判定されるので、switch 式で受ける
            var wasSent = sendResult switch
            {
                Sent => true,
                NotSent => false,
                null => throw new UnreachableException(),
            };
            if (!wasSent)
                return new Ok<AcknowledgeOrderResult>(new AcknowledgmentNotSent());

            var acknowledgment = new OrderAcknowledgmentSent(order.OrderId, order.CustomerInfo.EmailAddress);
            await saveAcknowledgment(acknowledgment);
            return new Ok<AcknowledgeOrderResult>(acknowledgment);
        };

    private static PricedOrder PricedOrderOf(OrderState state) => state switch
    {
        PendingStockOrder o => o.Order,
        ConfirmedOrder o => o.Order,
        CancelledOrder o => o.Order,
        null => throw new UnreachableException(),
    };
}
