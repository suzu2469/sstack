namespace Catalog.Infrastructure

open System.Collections.Concurrent
open Catalog.Contracts

/// 保存先（本番では DB）。
/// カタログは単純な CRUD なので、ドメイン型を作らずに保存データをそのまま扱う。
type ProductStore() =
    let products = ConcurrentDictionary<string, ProductSummary>()

    do
        for product in
            [ { ProductSummary.ProductCode = "W1234"; Name = "ウィジェット（小）"; UnitPrice = 10m }
              { ProductSummary.ProductCode = "W5678"; Name = "ウィジェット（大）"; UnitPrice = 25m }
              { ProductSummary.ProductCode = "G123"; Name = "ギズモ"; UnitPrice = 3.5m } ] do
            products[product.ProductCode] <- product

    member _.TryFind(productCode: string) : ProductSummary option =
        match products.TryGetValue productCode with
        | true, product -> Some product
        | false, _ -> None

    member _.All() : ProductSummary list =
        products.Values |> Seq.sortBy (fun p -> p.ProductCode) |> List.ofSeq

    member _.Save(product: ProductSummary) = products[product.ProductCode] <- product
