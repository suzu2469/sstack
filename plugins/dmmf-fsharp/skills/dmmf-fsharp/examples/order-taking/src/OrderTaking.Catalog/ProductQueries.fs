/// 読み取り（クエリ）。
/// 業務ルールも状態の変化もないので、ワークフローにせず、保存データから直接返す。
module OrderTaking.Catalog.ProductQueries

let findByCode (store: ProductStore) (productCode: string) : ProductSummary option = store.TryFind productCode

let list (store: ProductStore) : ProductSummary list = store.All()
