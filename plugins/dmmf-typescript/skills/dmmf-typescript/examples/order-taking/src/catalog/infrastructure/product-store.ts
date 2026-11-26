/** 保存形式（本番では DB のテーブル）。ドメイン型ではない */
export type ProductRecord = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
  readonly isPublished: boolean;
};

/**
 * 保存先（本番では DB）。
 * infrastructure なので、クラスや可変な Map を使ってよい（ルール10はドメインだけに適用する）。
 */
export class ProductStore {
  private readonly products = new Map<string, ProductRecord>(
    [
      { productCode: "W1234", name: "ウィジェット（小）", unitPrice: 10, isPublished: true },
      { productCode: "W5678", name: "ウィジェット（大）", unitPrice: 25, isPublished: true },
      { productCode: "G123", name: "ギズモ", unitPrice: 3.5, isPublished: true },
      { productCode: "G999", name: "ギズモ（発売前）", unitPrice: 50, isPublished: false },
    ].map((product) => [product.productCode, product]),
  );

  find(productCode: string): ProductRecord | undefined {
    return this.products.get(productCode);
  }

  all(): readonly ProductRecord[] {
    return [...this.products.values()].sort((a, b) => a.productCode.localeCompare(b.productCode));
  }

  save(product: ProductRecord): void {
    this.products.set(product.productCode, product);
  }
}
