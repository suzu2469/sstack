/// 単純な CRUD。入力の検証だけして保存する。
/// 「在庫がないと登録できない」のような業務ルールが入ってきたら、ワークフローに格上げする。
module OrderTaking.Catalog.ProductCommands

open System

let upsert (store: ProductStore) (request: UpsertProductRequest) : Result<unit, string list> =
    let errors =
        [ if String.IsNullOrWhiteSpace request.ProductCode then "ProductCode は必須です"
          if String.IsNullOrWhiteSpace request.Name then "Name は必須です"
          if request.UnitPrice < 0m then "UnitPrice は0以上にしてください" ]

    if List.isEmpty errors then
        store.Save
            { ProductSummary.ProductCode = request.ProductCode
              Name = request.Name
              UnitPrice = request.UnitPrice }

        Ok()
    else
        Error errors
