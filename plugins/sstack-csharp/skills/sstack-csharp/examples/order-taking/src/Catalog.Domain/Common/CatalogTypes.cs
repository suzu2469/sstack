using SharedKernel;

namespace Catalog.Domain.Common;

// カタログ コンテキストの型。注文コンテキストの ProductCode や Price とは別物（ルール12: 意図的な重複）。

/// <summary>カタログの製品コード（"W" + 数字4桁、または "G" + 数字3桁）</summary>
public sealed record CatalogProductCode
{
    public string Value { get; }
    private CatalogProductCode(string value) => Value = value;

    public static Result<CatalogProductCode, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateLike(fieldName, v => new CatalogProductCode(v), @"^(W\d{4}|G\d{3})$", input);
}

/// <summary>製品名（最大100文字）</summary>
public sealed record ProductName
{
    public string Value { get; }
    private ProductName(string value) => Value = value;

    public static Result<ProductName, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new ProductName(v), 100, input);
}

/// <summary>単価（0〜1000）</summary>
public sealed record UnitPrice
{
    public decimal Value { get; }
    private UnitPrice(decimal value) => Value = value;

    public static Result<UnitPrice, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateDecimal(fieldName, v => new UnitPrice(v), 0m, 1000m, input);
}

/// <summary>見積もりの数量（1〜10000の整数）</summary>
public sealed record QuoteQuantity
{
    public int Value { get; }
    private QuoteQuantity(int value) => Value = value;

    public static Result<QuoteQuantity, ValidationError> Create(string fieldName, decimal input) =>
        ConstrainedType.CreateInt(fieldName, v => new QuoteQuantity(v), 1, 10000, input);
}

/// <summary>金額（0以上）。操作の結果も0以上になるようにしてある</summary>
public sealed record Money
{
    public decimal Value { get; }
    private Money(decimal value) => Value = value;

    public static readonly Money Zero = new(0m);

    public static Money LineTotal(UnitPrice unitPrice, QuoteQuantity quantity) =>
        new(unitPrice.Value * quantity.Value);

    public static Money Sum(IEnumerable<Money> amounts) => new(amounts.Sum(a => a.Value));

    /// <summary>
    /// この金額の percent %（percent は 0〜100 に丸める）。0.01 未満は切り捨てる（業務ルール。金額は0以上なので、小さいほうへ切り捨てる）。
    /// 例: 1004.50 の 5% は 50.225 → 50.22（四捨五入なら 50.23）。decimal は10進で計算するので、2進の浮動小数点のような誤差は出ない
    /// </summary>
    public Money PercentRoundedDown(int percent)
    {
        var exact = Value * Math.Clamp(percent, 0, 100) / 100m;
        return new(decimal.Floor(exact * 100m) / 100m);
    }

    /// <summary>差し引き（0未満にはならない）</summary>
    public Money Minus(Money other) => new(Math.Max(0m, Value - other.Value));
}

/// <summary>利用者 ID</summary>
public sealed record UserId
{
    public string Value { get; }
    private UserId(string value) => Value = value;

    public static Result<UserId, ValidationError> Create(string fieldName, string? input) =>
        ConstrainedType.CreateString(fieldName, v => new UserId(v), 50, input);
}

// 操作している人。権限や可視性のルールの入力になる
public sealed record Anonymous;
public sealed record Customer(UserId UserId);
public sealed record CatalogAdmin(UserId UserId);
public union Actor(Anonymous, Customer, CatalogAdmin);

// 製品の公開状態
public sealed record Published;
public sealed record Hidden;
public union ProductVisibility(Published, Hidden);

public sealed record Product(
    CatalogProductCode Code,
    ProductName Name,
    UnitPrice UnitPrice,
    ProductVisibility Visibility);
