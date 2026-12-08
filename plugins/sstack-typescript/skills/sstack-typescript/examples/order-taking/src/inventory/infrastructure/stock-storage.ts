import type { InventoryEventDto } from "../contracts";
import { OrderReference, StockProductCode, StockQuantity } from "../domain/common/simple-types";
import type { GetAvailableStock, ReserveStockEvent, SaveStockReservation } from "../domain/reserve-stock";
import type { InventoryTransaction } from "./inventory-database";

// ワークフローの依存（I/O）の実装。ここに書くのは「どう読み書きするか」だけ（ルール7）。
// 何をいつ保存するか（引き当てるか、在庫をいくつにするか）はワークフローが決める。
// どちらも、呼び出し側が始めたトランザクションの中で使う。

// ルール8: ドメインイベント → 公開契約（contracts）
const toContract = (reserveEvent: ReserveStockEvent): InventoryEventDto => {
  switch (reserveEvent.kind) {
    case "StockReserved":
      return { type: "StockReserved", data: { orderId: OrderReference.value(reserveEvent.order) } };
    case "StockReservationFailed":
      return {
        type: "StockReservationFailed",
        data: {
          orderId: OrderReference.value(reserveEvent.order),
          shortProductCodes: reserveEvent.shortProducts.map(StockProductCode.value),
        },
      };
  }
};

export const getAvailableStock =
  (tx: InventoryTransaction): GetAvailableStock =>
  (productCode) => {
    const available = StockQuantity.create("Stock", tx.availableOf(StockProductCode.value(productCode)));
    // 保存済みのデータは検証済みなので、ここでの失敗はプログラミングエラー（例外でよい）
    if (!available.ok) return Promise.reject(new Error(`保存されている在庫数が不正です: ${available.error.message}`));
    return Promise.resolve(available.value);
  };

export const saveStockReservation =
  (tx: InventoryTransaction): SaveStockReservation =>
  (stock, reserveEvent) => {
    stock.forEach((level) => tx.setStock(StockProductCode.value(level.productCode), StockQuantity.value(level.quantity)));
    tx.addToOutbox(toContract(reserveEvent));
    return Promise.resolve();
  };
