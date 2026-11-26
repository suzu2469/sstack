import { err, mapError, ok, traverse, type Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import type { Actor, Product } from "../common/catalog-types";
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

// EnsureNotEmpty → 各行を priceLine（検証・見てよいか・行の金額） → createQuote（割引）

// 業務ルール: 小計が 1000 以上なら 5% 引き
const discountThreshold = 1000;
const discountPercent = 5;

const toQuoteError = (error: ValidationError): QuotePriceError => ({ kind: "Validation", error });

const ensureNotEmpty = (
  lines: readonly UnvalidatedQuoteLine[],
): Result<readonly UnvalidatedQuoteLine[], QuotePriceError> =>
  lines.length > 0
    ? ok(lines)
    : err(toQuoteError({ fieldName: "Lines", message: "見積もる製品を1つ以上指定してください" }));

// 見てはいけない製品は「存在しない」と同じ扱いにする（存在そのものを漏らさない）
const findVisibleProduct = (
  findProduct: FindProduct,
  actor: Actor,
  code: CatalogProductCode,
): Result<Product, QuotePriceError> => {
  const product = findProduct(code);
  return product !== undefined && ProductAccessPolicy.canView(actor, product.visibility)
    ? ok(product)
    : err({ kind: "ProductNotFound", productCode: CatalogProductCode.value(code) });
};

const priceLine =
  (findProduct: FindProduct, actor: Actor) =>
  (line: UnvalidatedQuoteLine): Result<QuoteLine, QuotePriceError> => {
    const code = mapError(toQuoteError)(CatalogProductCode.create("ProductCode", line.productCode));
    if (!code.ok) return code;
    const quantity = mapError(toQuoteError)(QuoteQuantity.create("Quantity", line.quantity));
    if (!quantity.ok) return quantity;
    const product = findVisibleProduct(findProduct, actor, code.value);
    if (!product.ok) return product;

    return ok({
      productCode: product.value.code,
      name: product.value.name,
      quantity: quantity.value,
      lineTotal: Money.lineTotal(product.value.unitPrice, quantity.value),
    });
  };

const createQuote = (lines: readonly QuoteLine[]): PriceQuote => {
  const subtotal = Money.sum(lines.map((line) => line.lineTotal));
  const discount = Money.value(subtotal) >= discountThreshold ? Money.percent(discountPercent, subtotal) : Money.zero;
  return { lines, subtotal, discount, total: Money.minus(discount, subtotal) };
};

export const quotePrice =
  (findProduct: FindProduct): QuotePriceWorkflow =>
  (query) => {
    const lines = ensureNotEmpty(query.lines);
    if (!lines.ok) return lines;
    const quoteLines = traverse(lines.value, priceLine(findProduct, query.actor));
    if (!quoteLines.ok) return quoteLines;
    return ok(createQuote(quoteLines.value));
  };
