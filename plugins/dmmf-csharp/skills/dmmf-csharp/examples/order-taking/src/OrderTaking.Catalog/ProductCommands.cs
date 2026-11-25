namespace OrderTaking.Catalog;

/// <summary>
/// 単純な CRUD。入力の検証だけして保存する。
/// 「在庫がないと登録できない」のような業務ルールが入ってきたら、ワークフローに格上げする。
/// </summary>
public sealed class ProductCommands(ProductStore store)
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
