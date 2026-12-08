import type { Hono } from "hono";
import type { CatalogQueries } from "../../catalog/contracts";
import type { MessageHandler, OutboxSource } from "../../messaging/outbox";
import { acknowledgeOrder, type AcknowledgeOrderWorkflow } from "../domain/acknowledge-order";
import { applyStockReservation, type ApplyStockReservationWorkflow } from "../domain/apply-stock-reservation";
import { OrderId } from "../domain/common/simple-types";
import { placeOrder, type PlaceOrderWorkflow } from "../domain/place-order";
import {
  createStockReservationHandlers,
  type ApplyStockReservationIn,
} from "./apply-stock-reservation/stock-reservation-handlers";
import { createOrderPlacedHandler } from "./acknowledge-order/order-placed-handler";
import { OrderingDatabase } from "./ordering-database";
import {
  findCommittedOrder,
  findOrder,
  saveAcknowledgment,
  savePlacedOrder,
  saveResolvedOrder,
  wasAcknowledged,
} from "./order-storage";
import { checkProductCodeExists, getProductPrice } from "./place-order/catalog-adapter";
import { toContract, toErrorDto, type PlaceOrderErrorDto } from "./place-order/event-mapping";
import { fakeCheckAddressExists, fakeSendOrderAcknowledgment } from "./place-order/external-services";
import { OrderFormDto, toUnvalidatedOrder } from "./place-order/order-form-dto";

// 注文コンテキストの入口。Host は compose と mapEndpoints を呼ぶだけにする。

/** 注文コンテキストを組み立てた結果 */
export type OrderingServices = {
  readonly database: OrderingDatabase;
  /** 注文を受け付ける（保存とアウトボックスへの記録までワークフローが行う） */
  readonly placeOrder: PlaceOrderWorkflow;
  /** 在庫の引き当て結果を反映する（1回の呼び出しが1つのトランザクション） */
  readonly applyStockReservation: ApplyStockReservationWorkflow;
  /** 確認メールを送る（OrderPlaced を受けて動く） */
  readonly acknowledgeOrder: AcknowledgeOrderWorkflow;
  /** アウトボックス（配信の対象） */
  readonly outbox: OutboxSource;
  /** イベントを受け取るハンドラー（他のコンテキストのイベントと、自分の OrderPlaced。ルール15） */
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

  const placeOrderWorkflow = placeOrder({
    checkProductCodeExists: checkProductCodeExists(catalog),
    checkAddressExists: fakeCheckAddressExists,
    getProductPrice: getProductPrice(catalog),
    savePlacedOrder: savePlacedOrder(database),
  });

  // 確認メールは外部への副作用なので、トランザクションで包まずに組み立てる（保存の依存だけが自分でトランザクションを持つ）
  const acknowledgeOrderWorkflow = acknowledgeOrder({
    findOrder: findCommittedOrder(database),
    wasAcknowledged: wasAcknowledged(database),
    createOrderAcknowledgmentLetter: (order) => ({
      kind: "HtmlString",
      html: `<p>ご注文 ${OrderId.value(order.orderId)} を承りました。</p>`,
    }),
    sendOrderAcknowledgment: fakeSendOrderAcknowledgment(options.log),
    saveAcknowledgment: saveAcknowledgment(database),
  });

  // 読み込みから保存までを1つのトランザクションにするため、トランザクションごとに依存を渡して組み立てる
  const applyStockReservationIn: ApplyStockReservationIn = (tx) =>
    applyStockReservation({ findOrder: findOrder(tx), saveResolvedOrder: saveResolvedOrder(tx) });

  return {
    database,
    placeOrder: placeOrderWorkflow,
    applyStockReservation: (outcome) => database.transaction((tx) => applyStockReservationIn(tx)(outcome)),
    acknowledgeOrder: acknowledgeOrderWorkflow,
    outbox: database.outboxSource,
    handlers: [
      ...createStockReservationHandlers(database, applyStockReservationIn, options.log),
      createOrderPlacedHandler(acknowledgeOrderWorkflow, options.log),
    ],
  };
};

export const mapEndpoints = (ordering: OrderingServices, app: Hono): Hono => {
  // HTTP の入口でするのは、DTO の検証と変換・ワークフローの呼び出し・応答への変換だけ（ルール8）
  // 注文は「在庫の引き当て待ち」として保存され、在庫コンテキストの結果を受けて確定か取り消しに進む（ルール15）
  // 確認メールは、コミットの後に OrderPlaced を受けた AcknowledgeOrder が送る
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
