/// 薄いクエリ（ルール11）。
/// 検証も計算もなく「読み込んで、見てよいものに絞り込む」だけなので、ワークフローのように PublicTypes / Implementation に分けない。
/// それでも「何を返すか」はアプリケーションの振る舞いなので Domain に置き、Infrastructure には読み込みの実装だけを書く。
/// 見てよいかの判定は必ずポリシーを通す。ポリシーを通さずにデータを返す入口を作らないよう、画面向けの関数は必ず Actor を受け取る。
module Catalog.Domain.ProductQueries

open Catalog.Domain.Common

// ---- 依存（読み込み） ----
type LoadProducts = unit -> Product list
type LoadProduct = CatalogProductCode -> Product option

/// 画面向け: 操作している人が見てよい製品の一覧
let listVisible (loadProducts: LoadProducts) (actor: Actor) : Product list =
    loadProducts () |> List.filter (fun product -> ProductAccessPolicy.canView actor product.Visibility)

/// 画面向け: 操作している人が見てよければ、その製品
let findVisible (loadProduct: LoadProduct) (actor: Actor) (productCode: CatalogProductCode) : Product option =
    loadProduct productCode
    |> Option.filter (fun product -> ProductAccessPolicy.canView actor product.Visibility)

/// 他のコンテキスト向け（Contracts の CatalogQueries）: 注文できる製品だけ
let findOrderable (loadProduct: LoadProduct) (productCode: CatalogProductCode) : Product option =
    loadProduct productCode
    |> Option.filter (fun product -> ProductAccessPolicy.isOrderable product.Visibility)
