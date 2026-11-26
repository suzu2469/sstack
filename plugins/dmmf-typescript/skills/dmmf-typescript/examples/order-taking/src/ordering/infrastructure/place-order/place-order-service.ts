import type { Result } from "../../../lib/result";
import type { PlaceOrderError, PlaceOrderEvent, PlaceOrderWorkflow, UnvalidatedOrder } from "../../domain/place-order";
import type { OrderingChange, OrderingDatabase } from "../ordering-database";
import { toContract } from "./event-mapping";

/** 注文を受け付けて保存する（ワークフロー + 保存とアウトボックスへの記録） */
export type PlaceOrderService = (
  order: UnvalidatedOrder,
) => Promise<Result<readonly PlaceOrderEvent[], PlaceOrderError>>;

const toChanges = (domainEvent: PlaceOrderEvent): readonly OrderingChange[] => [
  ...(domainEvent.kind === "OrderPlaced"
    ? [{ kind: "SaveOrder", order: { kind: "PendingStock", order: domainEvent.order } } as const]
    : []),
  { kind: "AddToOutbox", event: toContract(domainEvent) },
];

/**
 * 読み込み → 純粋なワークフロー → 書き込み（ルール7・15）。
 * 注文の保存（引き当て待ち）と、公開イベントのアウトボックスへの記録を、1つのトランザクションで行う。
 * 在庫の引き当ては、コミット後に OrderPlaced を受け取った在庫コンテキストが行う。
 */
export const createPlaceOrderService =
  (placeOrder: PlaceOrderWorkflow, database: OrderingDatabase): PlaceOrderService =>
  async (order) => {
    const result = await placeOrder(order);
    if (result.ok) database.commit(result.value.flatMap(toChanges));
    return result;
  };
