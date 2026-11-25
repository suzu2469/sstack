namespace Catalog.Contracts

// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのプロジェクトだけを参照し、カタログの内部（Domain、Infrastructure）には依存しない。

type ProductSummary =
    { ProductCode: string
      Name: string
      UnitPrice: decimal }

/// カタログが他のコンテキストに公開する問い合わせ（関数のレコード）
type CatalogQueries =
    { FindByCode: string -> ProductSummary option
      ListAll: unit -> ProductSummary list }
