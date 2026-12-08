import { isNonEmpty, type NonEmptyArray } from "../../../lib/non-empty-array";
import { err, mapError, ok, traverseNonEmpty, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Product } from "../common/catalog-types";
import { ProductAccessPolicy } from "../common/product-access-policy";
import { CatalogProductCode, Money, QuoteQuantity } from "../common/simple-types";
import type {
  FindProduct,
  PriceQuote,
  QuoteLine,
  QuotePriceError,
  QuotePriceWorkflow,
  UnvalidatedQuoteLine,
} from "./public-types";

// ステップ1 ensureNotEmpty → ステップ2 明細ごとに priceLine（検証・見積もれる製品か・明細金額） → ステップ3 createQuote（割引）

// 業務ルール: 小計が 1000 以上なら 5% 引き（0.01 未満は切り捨て）
const discountThreshold = 1000;
const discountPercent = 5;

const toQuoteError = (error: ValidationError): QuotePriceError => ({ kind: "Validation", error });

/** ステップ1: 明細が1つ以上あるかを確かめる */
const ensureNotEmpty = (
  lines: readonly UnvalidatedQuoteLine[],
): Result<NonEmptyArray<UnvalidatedQuoteLine>, QuotePriceError> =>
  isNonEmpty(lines)
    ? ok(lines)
    : err(toQuoteError({ fieldName: "Lines", message: "見積もる製品を1つ以上指定してください" }));

/**
 * 製品を読み込み、見積もれる製品か（公開中か。ProductAccessPolicy.isOrderable）を確かめる。
 * 誰が頼んでも同じで、カタログ管理者でも非公開の製品は見積もれない。ない製品と同じ「見つからない」にする
 * （非公開の製品があることを漏らさない）
 */
const findOrderableProduct = (findProduct: FindProduct, code: CatalogProductCode): Result<Product, QuotePriceError> => {
  const product = findProduct(code);
  return product !== undefined && ProductAccessPolicy.isOrderable(product.visibility)
    ? ok(product)
    : err({ kind: "ProductNotFound", productCode: CatalogProductCode.value(code) });
};

/** ステップ2（明細ごと）: 製品コード → 数量（1〜10000 の整数）を検証し、製品を読み込み、明細金額 = 単価 × 数量 */
const priceLine =
  (findProduct: FindProduct) =>
  (line: UnvalidatedQuoteLine): Result<QuoteLine, QuotePriceError> => {
    const code = mapError(toQuoteError)(CatalogProductCode.create("ProductCode", line.productCode));
    if (!code.ok) return code;
    const quantity = mapError(toQuoteError)(QuoteQuantity.create("Quantity", line.quantity));
    if (!quantity.ok) return quantity;
    const product = findOrderableProduct(findProduct, code.value);
    if (!product.ok) return product;

    return ok({
      productCode: product.value.code,
      name: product.value.name,
      quantity: quantity.value,
      lineTotal: Money.lineTotal(product.value.unitPrice, quantity.value),
    });
  };

/** ステップ3: 見積もりを作る。小計が1000以上なら、割引 = 小計の5%（0.01 未満は切り捨て）。合計 = 小計 − 割引 */
const createQuote = (lines: NonEmptyArray<QuoteLine>): PriceQuote => {
  const subtotal = Money.sum(lines.map((line) => line.lineTotal));
  const discount =
    Money.value(subtotal) >= discountThreshold ? Money.percentRoundedDown(discountPercent, subtotal) : Money.zero;
  return { lines, subtotal, discount, total: Money.minus(discount, subtotal) };
};

export const quotePrice =
  (findProduct: FindProduct): QuotePriceWorkflow =>
  (query) => {
    const lines = ensureNotEmpty(query.lines);
    if (!lines.ok) return lines;
    const quoteLines = traverseNonEmpty(lines.value, priceLine(findProduct));
    if (!quoteLines.ok) return quoteLines;
    return ok(createQuote(quoteLines.value));
  };
