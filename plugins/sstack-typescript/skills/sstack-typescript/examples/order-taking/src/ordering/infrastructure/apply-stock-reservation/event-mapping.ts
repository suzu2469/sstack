import type { OrderingEventDto } from "../../contracts";
import type { ApplyStockReservationEvent } from "../../domain/apply-stock-reservation";
import { OrderId, ProductCode } from "../../domain/common/simple-types";

// ルール8: ドメインイベント → 公開契約（contracts）への変換（常に成功する）

export const toContract = (applied: ApplyStockReservationEvent): OrderingEventDto => {
  switch (applied.kind) {
    case "OrderConfirmed":
      return { type: "OrderConfirmed", data: { orderId: OrderId.value(applied.order.orderId) } };
    case "OrderCancelled":
      return {
        type: "OrderCancelled",
        data: {
          orderId: OrderId.value(applied.order.orderId),
          shortProductCodes: applied.shortProducts.map(ProductCode.value),
        },
      };
  }
};
