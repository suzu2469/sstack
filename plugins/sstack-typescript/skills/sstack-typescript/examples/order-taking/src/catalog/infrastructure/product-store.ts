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

  /**
   * 製品コードがまだ登録されていないときだけ追加する。追加したら true、登録済みなら何も変えずに false。
   * 確かめることと追加することを1回の同期の呼び出しで行うので、その間に別の登録は入れない（登録済みの製品を上書きしない）。
   * 本番の DB では、製品コードを主キー（一意制約）にして INSERT し、一意制約の違反（または ON CONFLICT DO NOTHING で
   * 追加した行が0件）なら false にする。一意制約は分離レベルに関係なく守られる。先に SELECT で確かめてから
   * INSERT / UPSERT する書き方にはしない（確かめてから書くまでの間に、別の登録が入れる）。
   */
  insertIfAbsent(product: ProductRecord): boolean {
    if (this.products.has(product.productCode)) return false;
    this.products.set(product.productCode, product);
    return true;
  }
}
