import type { CatalogQueries } from "../../../catalog/contracts";
import { Price, ProductCode } from "../../domain/common/simple-types";
import type { CheckProductCodeExists, GetProductPrice } from "../../domain/place-order";

// 腐敗防止層（ルール12）。
// カタログ コンテキストの公開契約（catalog/contracts の CatalogQueries）を、
// 注文コンテキストが宣言した関数の型（CheckProductCodeExists、GetProductPrice）に合わせて変換する。
// 注文が import するのはカタログの contracts だけで、カタログの domain や infrastructure には依存しない。
// カタログ側の契約が変わっても、直すのはこのファイルだけで済む。

export const checkProductCodeExists =
  (catalog: CatalogQueries): CheckProductCodeExists =>
  (productCode) =>
    catalog.findOrderableByCode(ProductCode.value(productCode)) !== undefined;

// 注文のドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー（例外でよい）
export const getProductPrice =
  (catalog: CatalogQueries): GetProductPrice =>
  (productCode) => {
    const code = ProductCode.value(productCode);
    const product = catalog.findOrderableByCode(code);
    if (product === undefined) throw new Error(`存在確認済みのはずの製品が見つかりません: ${code}`);

    const price = Price.create("Price", product.unitPrice);
    if (!price.ok) throw new Error(`カタログの価格が注文で扱える範囲外です: ${price.error.message}`);
    return price.value;
  };
