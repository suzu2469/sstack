namespace Catalog.Contracts

// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのプロジェクトだけを参照し、カタログの内部（Domain、Infrastructure）には依存しない。

type ProductSummary =
    { ProductCode: string
      Name: string
      UnitPrice: decimal }

/// 他のコンテキストに公開する問い合わせ（関数のレコード）
type CatalogQueries =
    {
      /// 注文できる（公開中の）製品を探す。非公開の製品や存在しない製品は None
      FindOrderableByCode: string -> ProductSummary option }
