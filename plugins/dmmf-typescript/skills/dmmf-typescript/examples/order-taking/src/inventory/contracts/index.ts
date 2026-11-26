// 在庫コンテキストが外に公開する契約（イベント）。注文コンテキストはこれを受け取って注文を確定・取り消しする。
// ドメイン型は使わず、JSON にそのまま出せるプリミティブと配列だけで表す。

export type StockReservedDto = { readonly orderId: string };

export type StockReservationFailedDto = {
  readonly orderId: string;
  readonly shortProductCodes: readonly string[];
};

/** イベントの種類（type）と中身（data）の組 */
export type InventoryEventDto =
  | { readonly type: "StockReserved"; readonly data: StockReservedDto }
  | { readonly type: "StockReservationFailed"; readonly data: StockReservationFailedDto };
