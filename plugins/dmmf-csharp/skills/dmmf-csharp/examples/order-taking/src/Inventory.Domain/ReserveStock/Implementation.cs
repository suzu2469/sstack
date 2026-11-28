using Inventory.Domain.Common;
using SharedKernel;

namespace Inventory.Domain.ReserveStock;

// Validate → 今の在庫を読み込む → 製品ごとに必要な数量を合計して判断（純粋関数）→ 保存
public static class ReserveStockImplementation
{
    public static ReserveStockWorkflow Create(GetAvailableStock getAvailableStock, SaveStockReservation saveStockReservation) =>
        async command =>
        {
            var validated =
                from order in OrderReference.Create("OrderId", command.OrderId)
                from lines in command.Lines.Traverse(ToReservationLine)
                select new ValidatedReservation(order, lines);

            return await validated.MapAsync(async reservation =>
            {
                var required = RequiredByProduct(reservation.Lines);

                var available = new List<StockLevel>();
                foreach (var need in required)
                    available.Add(new StockLevel(need.ProductCode, await getAvailableStock(need.ProductCode)));

                var decision = Decide(reservation, required, available);
                await saveStockReservation(decision.Stock, decision.Event);
                return decision.Event;
            });
        };

    private sealed record ValidatedReservation(OrderReference Order, IReadOnlyList<ReservationLine> Lines);

    private sealed record Decision(IReadOnlyList<StockLevel> Stock, ReserveStockEvent Event);

    private static Result<ReservationLine, ValidationError> ToReservationLine(UnvalidatedReservationLine line) =>
        from code in StockProductCode.Create("ProductCode", line.ProductCode)
        from quantity in StockQuantity.Create("Quantity", line.Quantity)
        select new ReservationLine(code, quantity);

    /// <summary>製品ごとに、必要な数量を合計する</summary>
    private static IReadOnlyList<StockLevel> RequiredByProduct(IReadOnlyList<ReservationLine> lines) =>
        lines
            .GroupBy(line => line.ProductCode)
            .Select(group => new StockLevel(group.Key, StockQuantity.Sum(group.Select(line => line.Quantity))))
            .ToList();

    // 業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
    private static Decision Decide(
        ValidatedReservation reservation, IReadOnlyList<StockLevel> required, IReadOnlyList<StockLevel> available)
    {
        StockQuantity AvailableOf(StockProductCode code) =>
            available.First(level => level.ProductCode == code).Quantity;

        var shortProducts = required
            .Where(need => AvailableOf(need.ProductCode).IsLessThan(need.Quantity))
            .Select(need => need.ProductCode)
            .ToList();

        if (shortProducts.Count > 0)
            return new Decision([], new StockReservationFailed(reservation.Order, shortProducts));

        var remaining = required
            .Select(need => new StockLevel(need.ProductCode, AvailableOf(need.ProductCode).RemainingAfter(need.Quantity)))
            .ToList();
        return new Decision(remaining, new StockReserved(reservation.Order, reservation.Lines));
    }
}
