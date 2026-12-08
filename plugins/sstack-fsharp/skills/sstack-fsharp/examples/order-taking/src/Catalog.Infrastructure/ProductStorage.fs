/// ワークフローと薄いクエリの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
/// 読み込みは本と同じく同期の関数にしている。本番の DB なら Async を返す型にする。
module Catalog.Infrastructure.ProductStorage

open Catalog.Domain.Common
open Catalog.Domain.ProductQueries
open Catalog.Domain.RegisterProduct

let loadProducts (store: ProductStore) : LoadProducts =
    fun () -> store.All() |> List.map ProductMapping.toDomain

let loadProduct (store: ProductStore) : LoadProduct =
    fun productCode -> store.TryFind(CatalogProductCode.value productCode) |> Option.map ProductMapping.toDomain

let productCodeExists (store: ProductStore) : ProductCodeExists =
    fun productCode -> store.TryFind(CatalogProductCode.value productCode) |> Option.isSome

/// 製品コードがまだ登録されていないときだけ追加する。確かめることと追加することは、ストアの1回の呼び出し（TryAdd）で行う
let saveProduct (store: ProductStore) : SaveProduct =
    fun product ->
        async {
            if store.TryAdd(ProductMapping.toRecord product) then
                return SaveProductResult.Added
            else
                return SaveProductResult.AlreadyRegistered
        }
