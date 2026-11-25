using Catalog.Contracts;

namespace Catalog.Infrastructure;

/// <summary>製品の登録・更新の入力（HTTP の入力 DTO。カタログの外には公開しない）</summary>
public sealed record UpsertProductRequest(string? ProductCode, string? Name, decimal UnitPrice);

/// <summary>
/// 単純な CRUD。入力の検証だけして保存する（ルール11）。
/// 「在庫がないと登録できない」のような業務ルールが入ってきたら、Catalog.Domain にワークフローを作って格上げする。
/// </summary>
internal sealed class ProductCommands(ProductStore store)
{
    /// <returns>入力エラーの一覧。空なら保存に成功</returns>
    public IReadOnlyList<string> Upsert(UpsertProductRequest request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.ProductCode)) errors.Add("ProductCode は必須です");
        if (string.IsNullOrWhiteSpace(request.Name)) errors.Add("Name は必須です");
        if (request.UnitPrice < 0) errors.Add("UnitPrice は0以上にしてください");
        if (errors.Count > 0) return errors;

        store.Save(new ProductSummary(request.ProductCode!, request.Name!, request.UnitPrice));
        return [];
    }
}
