using System.Text.RegularExpressions;

namespace SharedKernel;

// 共有カーネル（ルール13）: 検証エラーと、制約付きの型を作るための共通ヘルパー。
// 注文とカタログの両方で使うようになったので、ここに移した。

public sealed record ValidationError(string FieldName, string Message);

/// <summary>制約付きの型を作るための共通ヘルパー</summary>
public static class ConstrainedType
{
    public static Result<T, ValidationError> CreateString<T>(
        string fieldName, Func<string, T> ctor, int maxLength, string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return Fail<T>(fieldName, "必須です");
        if (input.Length > maxLength) return Fail<T>(fieldName, $"{maxLength}文字以内で入力してください");
        return new Ok<T>(ctor(input));
    }

    public static Result<T, ValidationError> CreateLike<T>(
        string fieldName, Func<string, T> ctor, string pattern, string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return Fail<T>(fieldName, "必須です");
        if (!Regex.IsMatch(input, pattern)) return Fail<T>(fieldName, $"形式が正しくありません: '{input}'");
        return new Ok<T>(ctor(input));
    }

    public static Result<T, ValidationError> CreateInt<T>(
        string fieldName, Func<int, T> ctor, int min, int max, decimal input)
    {
        if (input != decimal.Truncate(input)) return Fail<T>(fieldName, "整数で入力してください");
        if (input < min || input > max) return Fail<T>(fieldName, $"{min}〜{max}の範囲で入力してください");
        return new Ok<T>(ctor((int)input));
    }

    public static Result<T, ValidationError> CreateDecimal<T>(
        string fieldName, Func<decimal, T> ctor, decimal min, decimal max, decimal input)
    {
        if (input < min || input > max) return Fail<T>(fieldName, $"{min}〜{max}の範囲で入力してください");
        return new Ok<T>(ctor(input));
    }

    private static Result<T, ValidationError> Fail<T>(string fieldName, string message) =>
        new Err<ValidationError>(new ValidationError(fieldName, message));
}
