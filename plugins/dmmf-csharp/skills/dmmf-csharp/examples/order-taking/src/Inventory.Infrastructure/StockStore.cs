using System.Diagnostics;
using Inventory.Contracts;
using Inventory.Domain.Common;
using Inventory.Domain.ReserveStock;
using SharedKernel;

namespace Inventory.Infrastructure;

/// <summary>
/// ワークフローの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
/// 何をいつ保存するか（引き当てるか、在庫をいくつにするか）はワークフローが決める。
/// </summary>
internal sealed class StockStore(InventorySession session)
{
    // GetAvailableStock に合うメソッド。保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー
    public Task<StockQuantity> GetAvailableAsync(StockProductCode productCode) =>
        Task.FromResult(StockQuantity.Create("Stock", session.AvailableOf(productCode.Value)).ValueOrThrow());

    // SaveStockReservation に合うメソッド: 在庫・アウトボックスへの記録を1つのトランザクションで行う
    public Task SaveReservationAsync(IReadOnlyList<StockLevel> stock, ReserveStockEvent reserveEvent)
    {
        foreach (var level in stock)
            session.SetStock(level.ProductCode.Value, level.Quantity.Value);
        session.AddToOutbox(ToContract(reserveEvent));
        return session.SaveChangesAsync();
    }

    // ルール8: ドメインイベント → 公開契約（Contracts）
    private static object ToContract(ReserveStockEvent reserveEvent) => reserveEvent switch
    {
        StockReserved reserved => new StockReservedDto(reserved.Order.Value),
        StockReservationFailed failed => new StockReservationFailedDto(
            failed.Order.Value, failed.ShortProducts.Select(p => p.Value).ToList()),
        null => throw new UnreachableException(),
    };
}
