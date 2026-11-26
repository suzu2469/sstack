import type { ProductSummary } from "../contracts";

/**
 * 保存先（本番では DB）。
 * カタログは単純な CRUD なので、ドメイン型を作らずに保存データをそのまま扱う。
 * Infrastructure なので、クラスや可変な Map を使ってよい（ルール10はドメインだけに適用する）。
 */
export class ProductStore {
  private readonly products = new Map<string, ProductSummary>(
    [
      { productCode: "W1234", name: "ウィジェット（小）", unitPrice: 10 },
      { productCode: "W5678", name: "ウィジェット（大）", unitPrice: 25 },
      { productCode: "G123", name: "ギズモ", unitPrice: 3.5 },
    ].map((product) => [product.productCode, product]),
  );

  find(productCode: string): ProductSummary | undefined {
    return this.products.get(productCode);
  }

  all(): readonly ProductSummary[] {
    return [...this.products.values()].sort((a, b) => a.productCode.localeCompare(b.productCode));
  }

  save(product: ProductSummary): void {
    this.products.set(product.productCode, product);
  }
}
