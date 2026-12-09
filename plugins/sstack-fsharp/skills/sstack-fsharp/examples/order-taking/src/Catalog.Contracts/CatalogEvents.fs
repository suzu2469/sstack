namespace Catalog.Contracts

// カタログ コンテキストが外に公開するイベント（検索インデックスの更新などに使う）。
// ドメイン型は使わず、プリミティブだけで表す。

type ProductRegisteredDto =
    { ProductCode: string
      Name: string
      UnitPrice: decimal
      IsPublished: bool }
