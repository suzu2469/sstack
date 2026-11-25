namespace OrderTaking.Catalog

// カタログ コンテキストが外に公開する契約。
// 他のコンテキストはこの型と ProductQueries / ProductCommands だけに依存し、内部の保存形式には依存しない。

type ProductSummary =
    { ProductCode: string
      Name: string
      UnitPrice: decimal }

[<CLIMutable>]
type UpsertProductRequest =
    { ProductCode: string
      Name: string
      UnitPrice: decimal }
