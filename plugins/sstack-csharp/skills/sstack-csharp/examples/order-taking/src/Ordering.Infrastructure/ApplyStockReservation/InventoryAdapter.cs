using Inventory.Contracts;
using Ordering.Domain.ApplyStockReservation;
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Infrastructure.ApplyStockReservation;

/// <summary>
/// 腐敗防止層（ルール12）: 在庫コンテキストの公開イベント（Inventory.Contracts）を、注文の言葉に変換する。
/// 在庫側の契約が変わっても、直すのはここだけで済む。
/// </summary>
internal static class InventoryAdapter
{
    // 在庫側から届くのは注文側が送った ID と製品コードなので、ここでの失敗はプログラミングエラー
    public static StockReservationOutcome ToOutcome(StockReservedDto reserved) =>
        new StockWasReserved(OrderId.Create("OrderId", reserved.OrderId).ValueOrThrow());

    public static StockReservationOutcome ToOutcome(StockReservationFailedDto failed) =>
        new StockWasShort(
            OrderId.Create("OrderId", failed.OrderId).ValueOrThrow(),
            failed.ShortProductCodes.Select(code => ProductCode.Create("ProductCode", code).ValueOrThrow()).ToList());
}
