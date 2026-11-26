namespace Catalog.Infrastructure

open System.Collections.Concurrent

/// 保存形式（本番では DB のテーブル）。ドメイン型ではない
type ProductRecord =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      IsPublished: bool }

/// 保存先（本番では DB）
type ProductStore() =
    let products = ConcurrentDictionary<string, ProductRecord>()

    do
        for product in
            [ { ProductRecord.ProductCode = "W1234"; Name = "ウィジェット（小）"; UnitPrice = 10m; IsPublished = true }
              { ProductRecord.ProductCode = "W5678"; Name = "ウィジェット（大）"; UnitPrice = 25m; IsPublished = true }
              { ProductRecord.ProductCode = "G123"; Name = "ギズモ"; UnitPrice = 3.5m; IsPublished = true }
              { ProductRecord.ProductCode = "G999"; Name = "ギズモ（発売前）"; UnitPrice = 50m; IsPublished = false } ] do
            products[product.ProductCode] <- product

    member _.TryFind(productCode: string) : ProductRecord option =
        match products.TryGetValue productCode with
        | true, product -> Some product
        | false, _ -> None

    member _.All() : ProductRecord list =
        products.Values |> Seq.sortBy (fun p -> p.ProductCode) |> List.ofSeq

    member _.Save(product: ProductRecord) = products[product.ProductCode] <- product
