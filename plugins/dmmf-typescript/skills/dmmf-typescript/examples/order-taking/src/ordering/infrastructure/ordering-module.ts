import type { Hono } from "hono";
import type { CatalogQueries } from "../../catalog/contracts";
import type { MessageHandler, OutboxSource } from "../../messaging/outbox";
import { applyStockReservation, type ApplyStockReservationWorkflow } from "../domain/apply-stock-reservation";
import { OrderId } from "../domain/common/simple-types";
import { placeOrder } from "../domain/place-order";
import { createStockReservationHandlers } from "./apply-stock-reservation/stock-reservation-handlers";
import { OrderingDatabase } from "./ordering-database";
import { checkProductCodeExists, getProductPrice } from "./place-order/catalog-adapter";
import { toContract, toErrorDto, type PlaceOrderErrorDto } from "./place-order/event-mapping";
import { fakeCheckAddressExists, fakeSendOrderAcknowledgment } from "./place-order/external-services";
import { OrderFormDto, toUnvalidatedOrder } from "./place-order/order-form-dto";
import { createPlaceOrderService, type PlaceOrderService } from "./place-order/place-order-service";

// 注文コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** 注文コンテキストを組み立てた結果 */
export type OrderingServices = {
  readonly database: OrderingDatabase;
  /** 注文を受け付けて保存する（ワークフロー + 保存とアウトボックスへの記録） */
  readonly placeOrder: PlaceOrderService;
  readonly applyStockReservation: ApplyStockReservationWorkflow;
  /** アウトボックス（配信の対象） */
  readonly outbox: OutboxSource;
  /** 他のコンテキストのイベントを受け取るハンドラー（ルール15） */
  readonly handlers: readonly MessageHandler[];
};

export type OrderingOptions = { readonly log: (message: string) => void };

/**
 * 合成ルート（ルール7）: ワークフローに依存（I/O）を渡して組み立てる。
 * 他のコンテキストからは contracts の形（CatalogQueries）だけを受け取る（ルール12）。
 */
export const compose = (
  catalog: CatalogQueries,
  options: OrderingOptions = { log: console.log },
): OrderingServices => {
  const database = new OrderingDatabase(); // 本番では DB 接続

  const workflow = placeOrder({
    checkProductCodeExists: checkProductCodeExists(catalog),
    checkAddressExists: fakeCheckAddressExists,
    getProductPrice: getProductPrice(catalog),
    createOrderAcknowledgmentLetter: (order) => ({
      kind: "HtmlString",
      html: `<p>ご注文 ${OrderId.value(order.orderId)} を承りました。</p>`,
    }),
    sendOrderAcknowledgment: fakeSendOrderAcknowledgment(options.log),
  });

  return {
    database,
    placeOrder: createPlaceOrderService(workflow, database),
    applyStockReservation,
    outbox: database.outboxSource,
    handlers: createStockReservationHandlers(database, applyStockReservation),
  };
};

export const mapEndpoints = (ordering: OrderingServices, app: Hono): Hono => {
  // 業務ルールのある処理なのでワークフロー（ルール11）
  // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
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
    return result.ok ? c.json(result.value.map(toContract), 202) : c.json(toErrorDto(result.error), 400);
  });

  return app;
};
