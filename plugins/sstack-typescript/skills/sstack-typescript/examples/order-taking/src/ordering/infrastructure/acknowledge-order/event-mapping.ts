import type { OrderingEventDto } from "../../contracts";
import type { OrderAcknowledgmentSent } from "../../domain/acknowledge-order";
import { EmailAddress, OrderId } from "../../domain/common/simple-types";

// ルール8: ドメインイベント → 公開契約（contracts）への変換（常に成功する）

export const toContract = (acknowledgment: OrderAcknowledgmentSent): OrderingEventDto => ({
  type: "OrderAcknowledgmentSent",
  data: {
    orderId: OrderId.value(acknowledgment.orderId),
    emailAddress: EmailAddress.value(acknowledgment.emailAddress),
  },
});
