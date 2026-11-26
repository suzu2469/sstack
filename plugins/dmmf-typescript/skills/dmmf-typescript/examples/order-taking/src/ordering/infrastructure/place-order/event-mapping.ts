import type { OrderingEventDto, PricedOrderLineDto } from "../../contracts";
import {
  BillingAmount,
  EmailAddress,
  OrderId,
  OrderLineId,
  OrderQuantity,
  Price,
  ProductCode,
} from "../../domain/common/simple-types";
import type { PricedOrderLine } from "../../domain/common/order-lifecycle";
import type { PlaceOrderError, PlaceOrderEvent } from "../../domain/place-order";

// ルール8: ドメイン型 → 公開契約（contracts）や応答 DTO への変換（常に成功する）。
// contracts はドメインを import できないので、変換はここ（Infrastructure）に置く。

const toLineDto = (line: PricedOrderLine): PricedOrderLineDto => ({
  orderLineId: OrderLineId.value(line.orderLineId),
  productCode: ProductCode.value(line.productCode),
  quantity: OrderQuantity.value(line.quantity),
  linePrice: Price.value(line.linePrice),
});

export const toContract = (domainEvent: PlaceOrderEvent): OrderingEventDto => {
  switch (domainEvent.kind) {
    case "OrderPlaced":
      return {
        type: "OrderPlaced",
        data: {
          orderId: OrderId.value(domainEvent.order.orderId),
          amountToBill: BillingAmount.value(domainEvent.order.amountToBill),
          lines: domainEvent.order.lines.map(toLineDto),
        },
      };
    case "BillableOrderPlaced":
      return {
        type: "BillableOrderPlaced",
        data: {
          orderId: OrderId.value(domainEvent.billable.orderId),
          amountToBill: BillingAmount.value(domainEvent.billable.amountToBill),
        },
      };
    case "AcknowledgmentSent":
      return {
        type: "OrderAcknowledgmentSent",
        data: {
          orderId: OrderId.value(domainEvent.acknowledgment.orderId),
          emailAddress: EmailAddress.value(domainEvent.acknowledgment.emailAddress),
        },
      };
  }
};

/** エラーの応答（HTTP の出力。注文コンテキストの中だけで使う） */
export type PlaceOrderErrorDto = {
  readonly code: "ValidationError" | "PricingError" | "InvalidRequest";
  readonly message: string;
  readonly fieldName: string | null;
};

export const toErrorDto = (error: PlaceOrderError): PlaceOrderErrorDto => {
  switch (error.kind) {
    case "Validation":
      return { code: "ValidationError", message: error.error.message, fieldName: error.error.fieldName };
    case "Pricing":
      return { code: "PricingError", message: error.error.message, fieldName: null };
  }
};
