/// 読み取り（クエリ）。Contracts の CatalogQueries の実装。
/// 業務ルールも状態の変化もないので、ワークフローにせず、保存データから直接返す（ルール11）。
module Catalog.Infrastructure.ProductQueries

open Catalog.Contracts

let findByCode (store: ProductStore) (productCode: string) : ProductSummary option = store.TryFind productCode

let list (store: ProductStore) : ProductSummary list = store.All()

/// 他のコンテキストに渡す、Contracts の形の問い合わせ
let create (store: ProductStore) : CatalogQueries =
    { FindByCode = findByCode store
      ListAll = fun () -> list store }
