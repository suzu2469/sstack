using Ordering.Domain.Common;
using Ordering.Domain.PlaceOrder;
using SharedKernel;

namespace Ordering.Infrastructure.PlaceOrder;

/// <summary>
/// 読み込み → 純粋なワークフロー → 書き込み（ルール7・15）。
/// 注文の保存（引き当て待ち）と、公開イベントのアウトボックスへの記録を、1つのトランザクションで行う。
/// 在庫の引き当ては、コミット後に OrderPlaced を受け取った在庫コンテキストが行う。
/// </summary>
public sealed class PlaceOrderService(PlaceOrderWorkflow placeOrder, OrderingDatabase database)
{
    public async Task<Result<IReadOnlyList<PlaceOrderEvent>, PlaceOrderError>> ExecuteAsync(UnvalidatedOrder order)
    {
        var result = await placeOrder(order);

        if (result is Ok<IReadOnlyList<PlaceOrderEvent>> ok)
        {
            database.Commit(transaction =>
            {
                foreach (var domainEvent in ok.Value)
                {
                    if (domainEvent is OrderPlaced placed)
                        transaction.SaveOrder(new PendingStockOrder(placed.Order));
                    transaction.AddToOutbox(EventMapping.ToContract(domainEvent).Data);
                }
            });
        }

        return result;
    }
}
