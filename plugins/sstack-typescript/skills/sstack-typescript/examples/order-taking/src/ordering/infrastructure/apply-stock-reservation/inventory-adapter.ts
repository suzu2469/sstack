import type { StockReservationFailedDto, StockReservedDto } from "../../../inventory/contracts";
import type { Result } from "../../../lib/result";
import type { ValidationError } from "../../../shared-kernel/validation";
import { OrderId, ProductCode } from "../../domain/common/simple-types";
import type { StockReservationOutcome } from "../../domain/apply-stock-reservation";

// 腐敗防止層（ルール12）: 在庫コンテキストの公開イベント（inventory/contracts）を、注文の言葉に変換する。
// 在庫側の契約が変わっても、直すのはここだけで済む。

// 在庫側から届くのは注文側が送った ID と製品コードなので、ここでの失敗はプログラミングエラー（例外でよい）
const orFail = <T>(result: Result<T, ValidationError>): T => {
  if (!result.ok) throw new Error(`在庫コンテキストから想定外のデータが届きました: ${result.error.message}`);
  return result.value;
};

export const fromReserved = (reserved: StockReservedDto): StockReservationOutcome => ({
  kind: "StockWasReserved",
  orderId: orFail(OrderId.create("OrderId", reserved.orderId)),
});

export const fromFailed = (failed: StockReservationFailedDto): StockReservationOutcome => ({
  kind: "StockWasShort",
  orderId: orFail(OrderId.create("OrderId", failed.orderId)),
  shortProducts: failed.shortProductCodes.map((code) => orFail(ProductCode.create("ProductCode", code))),
});
