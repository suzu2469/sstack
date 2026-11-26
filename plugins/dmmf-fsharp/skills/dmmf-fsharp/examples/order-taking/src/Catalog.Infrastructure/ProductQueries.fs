/// 薄いクエリ（ルール11）。
/// 検証も計算もなく「見てよいものを絞り込んで返す」だけなので、ワークフローにせず保存データから直接 DTO を返す。
/// ただし、見てよいかの判定は必ずドメインのポリシー（ProductAccessPolicy）を通す。
/// ポリシーを通さずにデータを返す入口を作らないよう、画面向けの関数は必ず Actor を受け取る。
module Catalog.Infrastructure.ProductQueries

open Catalog.Contracts
open Catalog.Domain.Common

/// 画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない）
type ProductListItemDto =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      IsPublished: bool }

let private toListItem (record: ProductRecord) : ProductListItemDto =
    { ProductListItemDto.ProductCode = record.ProductCode
      Name = record.Name
      UnitPrice = record.UnitPrice
      IsPublished = record.IsPublished }

let private canView actor record =
    ProductAccessPolicy.canView actor (ProductMapping.toVisibility record)

/// 画面向け: 操作している人が見てよい製品だけ
let listFor (store: ProductStore) (actor: Actor) : ProductListItemDto list =
    store.All() |> List.filter (canView actor) |> List.map toListItem

let findFor (store: ProductStore) (actor: Actor) (productCode: string) : ProductListItemDto option =
    store.TryFind productCode |> Option.filter (canView actor) |> Option.map toListItem

/// 他のコンテキスト向け（Contracts）: 注文できる製品だけ
let create (store: ProductStore) : CatalogQueries =
    { FindOrderableByCode =
        fun productCode ->
            store.TryFind productCode
            |> Option.filter (fun record -> ProductAccessPolicy.isOrderable (ProductMapping.toVisibility record))
            |> Option.map ProductMapping.toSummary }
