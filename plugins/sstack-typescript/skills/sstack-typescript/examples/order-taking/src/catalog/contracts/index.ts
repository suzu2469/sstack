// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのフォルダーだけを import し、カタログの内部（domain、infrastructure）には依存しない。

export type ProductSummary = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
};

/** カタログが他のコンテキストに公開する問い合わせ（関数のオブジェクト） */
export type CatalogQueries = {
  /** 注文できる（公開中の）製品を探す。非公開の製品や存在しない製品は undefined */
  readonly findOrderableByCode: (productCode: string) => ProductSummary | undefined;
};

/** 製品が登録された（検索インデックスの更新などに使う） */
export type ProductRegisteredDto = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
  readonly isPublished: boolean;
};
