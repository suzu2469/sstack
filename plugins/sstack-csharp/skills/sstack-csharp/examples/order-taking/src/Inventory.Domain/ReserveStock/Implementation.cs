using Inventory.Domain.Common;
using SharedKernel;

namespace Inventory.Domain.ReserveStock;

// Validate → 製品ごとに必要な数量を合計 → 今の在庫を読み込む → 判断（純粋関数）→ 保存
public static class ReserveStockImplementation
{
    public static ReserveStockWorkflow Create(GetAvailableStock getAvailableStock, SaveStockReservation saveStockReservation) =>
        command =>
            ValidateCommand(command).MapAsync(async reservation =>
            {
                var required = RequiredByProduct(reservation.Lines);

                // ステップ3: 製品ごとに、今の在庫数を読み込む
                var available = new List<StockLevel>();
                foreach (var need in required)
                    available.Add(new StockLevel(need.ProductCode, await getAvailableStock(need.ProductCode)));

                var decision = Decide(reservation, required, available);

                // ステップ5: 引き当て後の在庫数とイベントを保存する（足りなかったときはイベントだけ）
                await saveStockReservation(decision.Stock, decision.Event);
                return decision.Event;
            });

    private sealed record ValidatedReservation(OrderReference Order, NonEmptyList<ReservationLine> Lines);

    /// <summary>ある製品に必要な数量</summary>
    private sealed record Requirement(StockProductCode ProductCode, RequiredQuantity Quantity);

    private sealed record Decision(IReadOnlyList<StockLevel> Stock, ReserveStockEvent Event);

    // ステップ1: コマンドを検証する（注文 ID → 明細が1つ以上あるか → 明細ごとの製品コードと数量）。最初の検証エラーで終わる
    private static Result<ValidatedReservation, ValidationError> ValidateCommand(ReserveStockCommand command) =>
        from order in OrderReference.Create("OrderId", command.OrderId)
        from unvalidatedLines in NonEmptyList.Create("Lines", command.Lines)
        from lines in unvalidatedLines.Traverse(ToReservationLine)
        select new ValidatedReservation(order, lines);

    private static Result<ReservationLine, ValidationError> ToReservationLine(UnvalidatedReservationLine line) =>
        from code in StockProductCode.Create("ProductCode", line.ProductCode)
        from quantity in ReservationQuantity.Create("Quantity", line.Quantity)
        select new ReservationLine(code, quantity);

    /// <summary>ステップ2: 製品ごとに、必要な数量を合計する</summary>
    private static IReadOnlyList<Requirement> RequiredByProduct(NonEmptyList<ReservationLine> lines) =>
        lines
            .GroupBy(line => line.ProductCode)
            .Select(group => new Requirement(group.Key, RequiredQuantity.Sum(group.Select(line => line.Quantity))))
            .ToList();

    // ステップ4: 判断する。業務ルール: 全部引き当てられるときだけ引き当てる（一部だけの引き当てはしない）
    private static Decision Decide(
        ValidatedReservation reservation, IReadOnlyList<Requirement> required, IReadOnlyList<StockLevel> available)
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
