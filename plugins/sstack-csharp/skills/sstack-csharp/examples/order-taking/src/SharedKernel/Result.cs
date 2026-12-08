using System.Diagnostics;

namespace SharedKernel;

// 共有カーネル（ルール13）: 複数のコンテキストで意味が完全に同じ、小さな型だけを置く。
// ルール6: ドメインのエラーは例外ではなく Result で返す
public sealed record Ok<T>(T Value);
public sealed record Err<E>(E Error);
public union Result<T, E>(Ok<T>, Err<E>);

public static class ResultExtensions
{
    public static Result<U, E> Map<T, U, E>(this Result<T, E> result, Func<T, U> f) => result switch
    {
        Ok<T> ok => new Ok<U>(f(ok.Value)),
        Err<E> err => err,
        null => throw Uninitialized(),
    };

    public static Result<U, E> Bind<T, U, E>(this Result<T, E> result, Func<T, Result<U, E>> f) => result switch
    {
        Ok<T> ok => f(ok.Value),
        Err<E> err => err,
        null => throw Uninitialized(),
    };

    public static Result<T, E2> MapError<T, E1, E2>(this Result<T, E1> result, Func<E1, E2> f) => result switch
    {
        Ok<T> ok => ok,
        Err<E1> err => new Err<E2>(f(err.Error)),
        null => throw Uninitialized(),
    };

    public static async Task<Result<U, E>> MapAsync<T, U, E>(this Result<T, E> result, Func<T, Task<U>> f) => result switch
    {
        Ok<T> ok => new Ok<U>(await f(ok.Value)),
        Err<E> err => err,
        null => throw Uninitialized(),
    };

    /// <summary>成功なら非同期の処理（保存など、それ自体も失敗しうるもの）を続ける</summary>
    public static async Task<Result<U, E>> BindAsync<T, U, E>(this Result<T, E> result, Func<T, Task<Result<U, E>>> f) => result switch
    {
        Ok<T> ok => await f(ok.Value),
        Err<E> err => err,
        null => throw Uninitialized(),
    };

    // LINQ クエリ構文（from ... in ... select）で Result を合成するための Select / SelectMany。
    // F# のコンピュテーション式の代わりに使う。
    public static Result<U, E> Select<T, U, E>(this Result<T, E> result, Func<T, U> f) => result.Map(f);

    public static Result<R, E> SelectMany<T, U, R, E>(
        this Result<T, E> result, Func<T, Result<U, E>> bind, Func<T, U, R> project) =>
        result.Bind(t => bind(t).Map(u => project(t, u)));

    /// <summary>各要素に f を適用し、すべて成功ならリストを、最初のエラーがあればそれを返す。</summary>
    public static Result<IReadOnlyList<U>, E> Traverse<T, U, E>(this IEnumerable<T> source, Func<T, Result<U, E>> f)
    {
        var values = new List<U>();
        foreach (var item in source)
        {
            switch (f(item))
            {
                case Ok<U> ok:
                    values.Add(ok.Value);
                    break;
                case Err<E> err:
                    return err;
                case null:
                    throw Uninitialized();
            }
        }
        return new Ok<IReadOnlyList<U>>(values);
    }

    /// <summary>合成ルートとテスト専用。ドメインのコードでは使わない。</summary>
    public static T ValueOrThrow<T, E>(this Result<T, E> result) => result switch
    {
        Ok<T> ok => ok.Value,
        Err<E> err => throw new InvalidOperationException($"Result がエラーでした: {err.Error}"), // sstack-ignore: 合成ルートとテスト専用
        null => throw Uninitialized(),
    };

    // union は struct なので default 値（中身が null）があり得る。
    // それはプログラミングエラーなので、ここだけは例外にする（ルール6の例外）。
    private static UnreachableException Uninitialized() =>
        new("初期化されていない Result（default 値）です。");
}
