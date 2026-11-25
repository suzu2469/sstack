/// 単純な CRUD。入力の検証だけして保存する（ルール11）。
/// 「在庫がないと登録できない」のような業務ルールが入ってきたら、Catalog.Domain にワークフローを作って格上げする。
module Catalog.Infrastructure.ProductCommands

open System
open Catalog.Contracts

/// 製品の登録・更新の入力（HTTP の入力 DTO。カタログの外には公開しない）
[<CLIMutable>]
type UpsertProductRequest =
    { ProductCode: string
      Name: string
      UnitPrice: decimal }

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
