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

/// <summary>在庫の数量（0以上。個数でも重さでもよい）</summary>
public sealed record StockQuantity
{
    public decimal Value { get; }
    private StockQuantity(decimal value) => Value = value;

    public static Result<StockQuantity, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new StockQuantity(v), 0m, 1_000_000m, input);

    public static StockQuantity Sum(IEnumerable<StockQuantity> quantities) =>
        new(quantities.Sum(q => q.Value));

    public bool IsLessThan(StockQuantity other) => Value < other.Value;

    /// <summary>引き当てた後の在庫。足りることを IsLessThan で確かめてから呼ぶ（足りなければ 0）</summary>
    public StockQuantity RemainingAfter(StockQuantity reserved) => new(Math.Max(Value - reserved.Value, 0m));
}

/// <summary>引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの）</summary>
public sealed record OrderReference
{
    public string Value { get; }
    private OrderReference(string value) => Value = value;

    public static Result<OrderReference, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new OrderReference(v), 50, input);
}
