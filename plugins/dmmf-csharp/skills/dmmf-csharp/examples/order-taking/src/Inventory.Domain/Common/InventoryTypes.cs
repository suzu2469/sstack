using SharedKernel;

namespace Inventory.Domain.Common;

// 在庫コンテキストの型。注文やカタログの製品コードとは別物（ルール12: 意図的な重複）。

/// <summary>在庫の製品コード</summary>
public sealed record StockProductCode
{
    public string Value { get; }
    private StockProductCode(string value) => Value = value;

    public static Result<StockProductCode, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new StockProductCode(v), @"^(W\d{4}|G\d{3})$", input);
}

/// <summary>在庫の数量（0〜1000000。製品の単位: ウィジェットは個数、ギズモは kg）</summary>
public sealed record StockQuantity
{
    public decimal Value { get; }
    private StockQuantity(decimal value) => Value = value;

    public static Result<StockQuantity, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new StockQuantity(v), 0m, 1_000_000m, input);

    public bool IsLessThan(RequiredQuantity required) => Value < required.Value;

    /// <summary>引き当てた後の在庫。足りることを IsLessThan で確かめてから呼ぶ（足りなければ 0）。今の在庫より増えることはない</summary>
    public StockQuantity RemainingAfter(RequiredQuantity reserved) => new(Math.Max(Value - reserved.Value, 0m));
}

/// <summary>
/// 引き当てる数量（0 より大きく 1000000 以下。製品の単位: ウィジェットは個数、ギズモは kg）。
/// 0 は受け付けない（引き当てるものがないのに、引き当てたことにしない）。ギズモの 0.05 kg なども受け付ける。
/// </summary>
public sealed record ReservationQuantity
{
    public decimal Value { get; }
    private ReservationQuantity(decimal value) => Value = value;

    public static Result<ReservationQuantity, ValidationError> Create(string fieldName, decimal input) =>
        input > 0m && input <= 1_000_000m
            ? new Ok<ReservationQuantity>(new ReservationQuantity(input))
            : new Err<ValidationError>(new ValidationError(fieldName, "0より大きく1000000以下で入力してください"));
}

/// <summary>ある製品に必要な数量（その製品の引き当てる数量の合計。明細ごとの上限はあるが、合計には上限がない）</summary>
public sealed record RequiredQuantity
{
    public decimal Value { get; }
    private RequiredQuantity(decimal value) => Value = value;

    public static RequiredQuantity Sum(IEnumerable<ReservationQuantity> quantities) =>
        new(quantities.Sum(q => q.Value));
}

/// <summary>引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの）</summary>
public sealed record OrderReference
{
    public string Value { get; }
    private OrderReference(string value) => Value = value;

    public static Result<OrderReference, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new OrderReference(v), 50, input);
}
