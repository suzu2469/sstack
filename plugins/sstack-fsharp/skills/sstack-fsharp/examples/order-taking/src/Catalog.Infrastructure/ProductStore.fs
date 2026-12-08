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

    /// 製品コードがまだなければ追加して true、登録済みなら何も変えずに false を返す（上書きしない）。
    /// 確かめることと追加することを1回の呼び出しで行うので、間に別の登録が入らない（ConcurrentDictionary.TryAdd）。
    /// 本番の DB では、製品コードを主キー（一意制約）にして INSERT し、一意制約の違反を「登録済み」として返す。
    /// 一意制約は分離レベルに関係なく守られる（register-product.md の「決めたこと」）。
    member _.TryAdd(product: ProductRecord) : bool = products.TryAdd(product.ProductCode, product)
