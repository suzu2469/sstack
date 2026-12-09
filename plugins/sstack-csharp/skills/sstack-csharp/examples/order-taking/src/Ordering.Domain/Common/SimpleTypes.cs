using System.Diagnostics;
using SharedKernel;

namespace Ordering.Domain.Common;

// ルール1: プリミティブを裸で使わず、制約付きの型で包む。
// - コンストラクタは private、生成は Create（スマートコンストラクタ）だけ
// - 位置指定レコードにしない（public コンストラクタと with 式で検証をすり抜けられるため）
// - record struct にしない（default で検証をすり抜けられるため）

/// <summary>最大50文字の空でない文字列</summary>
public sealed record String50
{
    public string Value { get; }
    private String50(string value) => Value = value;

    public static Result<String50, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new String50(v), 50, input);

    /// <summary>空なら null（値なし）として成功させる</summary>
    public static Result<String50?, ValidationError> CreateOptional(string fieldName, string? input) =>
        string.IsNullOrWhiteSpace(input)
            ? new Ok<String50?>(null)
            : Create(fieldName, input).Map(s => (String50?)s);
}

public sealed record EmailAddress
{
    public string Value { get; }
    private EmailAddress(string value) => Value = value;

    public static Result<EmailAddress, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new EmailAddress(v), @"^[^@\s]+@[^@\s]+$", input);
}

/// <summary>郵便番号（123-4567 または 1234567）</summary>
public sealed record ZipCode
{
    public string Value { get; }
    private ZipCode(string value) => Value = value;

    public static Result<ZipCode, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new ZipCode(v), @"^\d{3}-?\d{4}$", input);
}

public sealed record OrderId
{
    public string Value { get; }
    private OrderId(string value) => Value = value;

    public static Result<OrderId, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new OrderId(v), 50, input);
}

public sealed record OrderLineId
{
    public string Value { get; }
    private OrderLineId(string value) => Value = value;

    public static Result<OrderLineId, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new OrderLineId(v), 50, input);
}

/// <summary>ウィジェットの製品コード: "W" + 数字4桁</summary>
public sealed record WidgetCode
{
    public string Value { get; }
    private WidgetCode(string value) => Value = value;

    public static Result<WidgetCode, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new WidgetCode(v), @"^W\d{4}$", input);
}

/// <summary>ギズモの製品コード: "G" + 数字3桁</summary>
public sealed record GizmoCode
{
    public string Value { get; }
    private GizmoCode(string value) => Value = value;

    public static Result<GizmoCode, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new GizmoCode(v), @"^G\d{3}$", input);
}

// ルール2: 「AまたはB」は union で表す
public union ProductCode(WidgetCode, GizmoCode)
{
    // union には組み込みの Value（object）があるので、別の名前にする
    public string Code => this switch
    {
        WidgetCode w => w.Value,
        GizmoCode g => g.Value,
        null => throw new UnreachableException(),
    };

    public static Result<ProductCode, ValidationError> Create(string fieldName, string? code) => code switch
    {
        { } c when c.StartsWith('W') => WidgetCode.Create(fieldName, c).Map(w => (ProductCode)w),
        { } c when c.StartsWith('G') => GizmoCode.Create(fieldName, c).Map(g => (ProductCode)g),
        _ => new Err<ValidationError>(new ValidationError(fieldName, $"不明な製品コードです: '{code}'")), // sstack-ignore: string への switch
    };
}

/// <summary>個数（1〜1000の整数）</summary>
public sealed record UnitQuantity
{
    public int Value { get; }
    private UnitQuantity(int value) => Value = value;

    public static Result<UnitQuantity, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateInt(fieldName, v => new UnitQuantity(v), 1, 1000, input);
}

/// <summary>重さ（0.05〜100kg）</summary>
public sealed record KilogramQuantity
{
    public decimal Value { get; }
    private KilogramQuantity(decimal value) => Value = value;

    public static Result<KilogramQuantity, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new KilogramQuantity(v), 0.05m, 100m, input);
}

// ルール3: 「ウィジェットは個数、ギズモは重さ」という業務ルールを型で表す
public union OrderQuantity(UnitQuantity, KilogramQuantity)
{
    public decimal Amount => this switch
    {
        UnitQuantity u => u.Value,
        KilogramQuantity k => k.Value,
        null => throw new UnreachableException(),
    };

    public static Result<OrderQuantity, ValidationError> Create(
        string fieldName, ProductCode productCode, decimal quantity) => productCode switch
    {
        WidgetCode => UnitQuantity.Create(fieldName, quantity).Map(q => (OrderQuantity)q),
        GizmoCode => KilogramQuantity.Create(fieldName, quantity).Map(q => (OrderQuantity)q),
        null => throw new UnreachableException(),
    };
}

/// <summary>単価・明細金額（0〜1000）</summary>
public sealed record Price
{
    public decimal Value { get; }
    private Price(decimal value) => Value = value;

    public static Result<Price, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new Price(v), 0m, 1000m, input);

    public Result<Price, ValidationError> Multiply(decimal quantity) => Create("LinePrice", Value * quantity);
}

/// <summary>請求額（0〜10000）</summary>
public sealed record BillingAmount
{
    public decimal Value { get; }
    private BillingAmount(decimal value) => Value = value;

    public static Result<BillingAmount, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new BillingAmount(v), 0m, 10000m, input);

    public static Result<BillingAmount, ValidationError> SumPrices(IEnumerable<Price> prices) =>
        Create("AmountToBill", prices.Sum(p => p.Value));
}
