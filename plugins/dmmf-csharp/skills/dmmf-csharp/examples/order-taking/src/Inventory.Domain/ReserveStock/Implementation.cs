using Inventory.Domain.Common;
using SharedKernel;

namespace Inventory.Domain.ReserveStock;

// Validate → 製品ごとに必要な数量を合計 → 足りない製品があれば失敗、なければ引き当て
public static class ReserveStockImplementation
{
    public static ReserveStockWorkflow Create(GetAvailableStock getAvailableStock) =>
        command =>
            from order in OrderReference.Create("OrderId", command.OrderId)
            from lines in command.Lines.Traverse(ToReservationLine)
            select Decide(getAvailableStock, order, lines);

    private static Result<ReservationLine, ValidationError> ToReservationLine(UnvalidatedReservationLine line) =>
        from code in StockProductCode.Create("ProductCode", line.ProductCode)
        from quantity in StockQuantity.Create("Quantity", line.Quantity)
        select new ReservationLine(code, quantity);

    // 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
    private static ReserveStockEvent Decide(
        GetAvailableStock getAvailableStock, OrderReference order, IReadOnlyList<ReservationLine> lines)
    {
        var shortProducts = lines
            .GroupBy(line => line.ProductCode)
            .Where(group => getAvailableStock(group.Key).IsLessThan(StockQuantity.Sum(group.Select(l => l.Quantity))))
            .Select(group => group.Key)
            .ToList();

        return shortProducts.Count == 0
            ? new StockReserved(order, lines)
            : new StockReservationFailed(order, shortProducts);
    }
}
