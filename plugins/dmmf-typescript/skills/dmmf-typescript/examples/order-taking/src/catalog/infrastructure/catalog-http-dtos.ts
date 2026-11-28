import { z } from "zod";
import { CatalogProductCode, Money, ProductName, QuoteQuantity, UnitPrice } from "../domain/common/simple-types";
import type { Product } from "../domain/common/catalog-types";
import { ProductAccessPolicy } from "../domain/common/product-access-policy";
import type { PriceQuote, QuotePriceError, UnvalidatedQuoteLine } from "../domain/quote-price";
import type { RegisterProductError, UnvalidatedProduct } from "../domain/register-product";

// HTTP の入力・出力 DTO と、ドメイン型との変換（ルール8）。カタログの外には公開しない。
// zod には形の確認だけを書き、業務ルール（文字数や範囲）はドメインの制約付きの型に任せる。

export const RegisterProductRequest = z.object({
  productCode: z.string().default(""),
  name: z.string().default(""),
  unitPrice: z.number(),
  publish: z.boolean().default(false),
});

export const QuoteRequest = z.object({
  lines: z.array(z.object({ productCode: z.string().default(""), quantity: z.number() })).default([]),
});

export const toUnvalidatedProduct = (request: z.infer<typeof RegisterProductRequest>): UnvalidatedProduct => request;

export const toUnvalidatedLines = (request: z.infer<typeof QuoteRequest>): readonly UnvalidatedQuoteLine[] =>
  request.lines;

/** 画面に返す製品の一覧の行（HTTP の出力。カタログの外には公開しない） */
export type ProductListItemDto = {
  readonly productCode: string;
  readonly name: string;
  readonly unitPrice: number;
  readonly isPublished: boolean;
};

export const toProductListItem = (product: Product): ProductListItemDto => ({
  productCode: CatalogProductCode.value(product.code),
  name: ProductName.value(product.name),
  unitPrice: UnitPrice.value(product.unitPrice),
  isPublished: ProductAccessPolicy.isOrderable(product.visibility),
});

export type PriceQuoteDto = {
  readonly lines: readonly {
    readonly productCode: string;
    readonly name: string;
    readonly quantity: number;
    readonly lineTotal: number;
  }[];
  readonly subtotal: number;
  readonly discount: number;
  readonly total: number;
};

export const fromQuote = (quote: PriceQuote): PriceQuoteDto => ({
  lines: quote.lines.map((line) => ({
    productCode: CatalogProductCode.value(line.productCode),
    name: ProductName.value(line.name),
    quantity: QuoteQuantity.value(line.quantity),
    lineTotal: Money.value(line.lineTotal),
  })),
  subtotal: Money.value(quote.subtotal),
  discount: Money.value(quote.discount),
  total: Money.value(quote.total),
});

export type CatalogErrorDto = {
  readonly code: string;
  readonly message: string;
  readonly fieldName: string | null;
};

export const fromRegisterError = (
  error: RegisterProductError,
): { readonly status: 400 | 403 | 409; readonly body: CatalogErrorDto } => {
  switch (error.kind) {
    case "NotAuthorized":
      return { status: 403, body: { code: "NotAuthorized", message: error.reason, fieldName: null } };
    case "Validation":
      return {
        status: 400,
        body: { code: "ValidationError", message: error.error.message, fieldName: error.error.fieldName },
      };
    case "DuplicateProductCode":
      return {
        status: 409,
        body: {
          code: "DuplicateProductCode",
          message: `製品コード ${CatalogProductCode.value(error.productCode)} は登録済みです`,
          fieldName: "ProductCode",
        },
      };
  }
};

export const fromQuoteError = (
  error: QuotePriceError,
): { readonly status: 400 | 404; readonly body: CatalogErrorDto } => {
  switch (error.kind) {
    case "Validation":
      return {
        status: 400,
        body: { code: "ValidationError", message: error.error.message, fieldName: error.error.fieldName },
      };
    case "ProductNotFound":
      return {
        status: 404,
        body: { code: "ProductNotFound", message: `製品 ${error.productCode} が見つかりません`, fieldName: "ProductCode" },
      };
  }
};
