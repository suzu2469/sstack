import type { Hono } from "hono";
import type { CatalogQueries } from "../../catalog/contracts";
import { OrderId } from "../domain/common/simple-types";
import { placeOrder, type PlaceOrderWorkflow } from "../domain/place-order";
import { checkProductCodeExists, getProductPrice } from "./place-order/catalog-adapter";
import { toContract, toErrorDto, type PlaceOrderErrorDto } from "./place-order/event-mapping";
import { fakeCheckAddressExists, fakeSendOrderAcknowledgment } from "./place-order/external-services";
import { OrderFormDto, toUnvalidatedOrder } from "./place-order/order-form-dto";

// 注文コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** 注文コンテキストを組み立てた結果（ワークフローごとに1つ） */
export type OrderingServices = { readonly placeOrder: PlaceOrderWorkflow };

export type OrderingOptions = { readonly log: (message: string) => void };

/**
 * 合成ルート（ルール7）: ワークフローに依存（I/O）を渡して組み立てる。
 * 他のコンテキストからは Contracts の形（CatalogQueries）だけを受け取る（ルール12）。
 */
export const compose = (
  catalog: CatalogQueries,
  options: OrderingOptions = { log: console.log },
): OrderingServices => ({
  placeOrder: placeOrder({
    checkProductCodeExists: checkProductCodeExists(catalog),
    checkAddressExists: fakeCheckAddressExists,
    getProductPrice: getProductPrice(catalog),
    createOrderAcknowledgmentLetter: (order) => ({
      kind: "HtmlString",
      html: `<p>ご注文 ${OrderId.value(order.orderId)} を承りました。</p>`,
    }),
    sendOrderAcknowledgment: fakeSendOrderAcknowledgment(options.log),
  }),
});

export const mapEndpoints = (ordering: OrderingServices, app: Hono): Hono => {
  // 業務ルールのある処理なのでワークフロー（ルール11）
  // I/O（入力の読み取り）→ 純粋なドメイン処理 → I/O（応答）の順に並べる
  app.post("/orders", async (c) => {
    const form = OrderFormDto.safeParse(await c.req.json().catch(() => undefined));
    if (!form.success) {
      const error: PlaceOrderErrorDto = {
        code: "InvalidRequest",
        message: "リクエストの形式が正しくありません",
        fieldName: form.error.issues[0]?.path.join(".") ?? null,
      };
      return c.json(error, 400);
    }

    const result = await ordering.placeOrder(toUnvalidatedOrder(form.data));
    return result.ok ? c.json(result.value.map(toContract)) : c.json(toErrorDto(result.error), 400);
  });

  return app;
};
