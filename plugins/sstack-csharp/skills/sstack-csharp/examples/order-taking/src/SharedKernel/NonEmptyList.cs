using System.Collections;
using System.Collections.Immutable;

namespace SharedKernel;

// 共有カーネル（ルール13）: 1つ以上の要素を持つリスト。
// ルール3: 「明細は1つ以上」のような、空であってはならない集合を型で表す。
// 注文の検証（PlaceOrder）、在庫の引き当て（ReserveStock）、見積もり（QuotePrice）の3つで使うので、ここに置く。

/// <summary>1つ以上の要素を持つ、不変のリスト。作れるのは NonEmptyList.Create と Traverse だけ</summary>
public sealed class NonEmptyList<T> : IReadOnlyList<T>
{
    private readonly ImmutableArray<T> items;

    private NonEmptyList(ImmutableArray<T> items) => this.items = items;

    /// <summary>NonEmptyList.Create から呼ぶ。空でないことを確かめてから呼ぶ</summary>
    internal static NonEmptyList<T> OfNonEmpty(IEnumerable<T> items) => new(items.ToImmutableArray());

    public int Count => items.Length;

    public T this[int index] => items[index];

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// 各要素に f を適用し、すべて成功なら同じ数の要素の NonEmptyList を、最初のエラーがあればそれを返す。
    /// 要素の数は変わらないので、結果も1つ以上のまま。
    /// </summary>
    public Result<NonEmptyList<U>, E> Traverse<U, E>(Func<T, Result<U, E>> f) =>
        items.Traverse(f).Map(values => NonEmptyList<U>.OfNonEmpty(values));
}

public static class NonEmptyList
{
    /// <summary>1つ以上あれば NonEmptyList を、空なら検証エラーを返す</summary>
    public static Result<NonEmptyList<T>, ValidationError> Create<T>(string fieldName, IReadOnlyList<T> items) =>
        items.Count > 0
            ? new Ok<NonEmptyList<T>>(NonEmptyList<T>.OfNonEmpty(items))
            : new Err<ValidationError>(new ValidationError(fieldName, "1つ以上指定してください"));
}
