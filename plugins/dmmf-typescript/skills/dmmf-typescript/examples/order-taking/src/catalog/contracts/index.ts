// カタログ コンテキストが他のコンテキストに公開する契約。
// 他のコンテキストはこのフォルダーだけを import し、カタログの内部（domain、infrastructure）には依存しない。

export type ProductSummary = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
};

/** カタログが他のコンテキストに公開する問い合わせ（関数のオブジェクト） */
export type CatalogQueries = {
  readonly findByCode: (productCode: string) => ProductSummary | undefined;
  readonly listAll: () => readonly ProductSummary[];
};
