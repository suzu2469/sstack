import { z } from "zod";
import type { UnvalidatedOrder } from "../../domain/place-order";

// ルール8: HTTP の入力 DTO → 未検証のドメイン型
// HTTP の入力は注文コンテキストの中だけで使うので、contracts ではなくここに置く。
//
// zod で確かめるのは「JSON の形」だけ（オブジェクトか、文字列か、数値か）。
// 文字数・形式・範囲などの業務ルールはここに書かず、ドメインの制約付きの型で検証する。
// 項目がないときは空文字にしておき、「必須です」のエラーはドメインに出させる。

const text = z.string().optional().default("");

const AddressDto = z
  .object({ addressLine1: text, addressLine2: text, city: text, zipCode: text })
  .optional()
  .default({ addressLine1: "", addressLine2: "", city: "", zipCode: "" });

export const OrderFormDto = z.object({
  orderId: text,
  customerInfo: z
    .object({ firstName: text, lastName: text, emailAddress: text })
    .optional()
    .default({ firstName: "", lastName: "", emailAddress: "" }),
  shippingAddress: AddressDto,
  billingAddress: AddressDto,
  lines: z
    .array(z.object({ orderLineId: text, productCode: text, quantity: z.number() }))
    .optional()
    .default([]),
});

export type OrderFormDto = z.infer<typeof OrderFormDto>;

/** DTO → 未検証のドメイン型（常に成功する変換。検証はドメインで行う） */
export const toUnvalidatedOrder = (dto: OrderFormDto): UnvalidatedOrder => ({
  orderId: dto.orderId,
  customerInfo: dto.customerInfo,
  shippingAddress: dto.shippingAddress,
  billingAddress: dto.billingAddress,
  lines: dto.lines,
});
