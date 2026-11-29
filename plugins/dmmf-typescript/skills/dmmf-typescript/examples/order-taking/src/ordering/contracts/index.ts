// 注文コンテキストが外に公開する契約（イベント）。
// 請求や配送などの他のコンテキストは、このフォルダーだけを import してイベントを受け取る。
// ドメイン型（判別共用体や制約付きの型）は使わず、JSON にそのまま出せるプリミティブと配列だけで表す。
// Contracts はどこにも依存しない（ドメインも import しない）。ドメイン型からの変換は Infrastructure に置く。

export type PricedOrderLineDto = {
  readonly orderLineId: string;
  readonly productCode: string;
  readonly quantity: number;
  readonly linePrice: number;
};

export type OrderPlacedDto = {
  readonly orderId: string;
  readonly amountToBill: number;
  readonly lines: readonly PricedOrderLineDto[];
};

export type BillableOrderPlacedDto = {
  readonly orderId: string;
  readonly amountToBill: number;
};

/** 確認メールを送った（AcknowledgeOrder ワークフローが送ったことを保存するときに、アウトボックスに記録する） */
export type OrderAcknowledgmentSentDto = {
  readonly orderId: string;
  readonly emailAddress: string;
};

/** 注文が確定した（在庫を引き当て済み） */
export type OrderConfirmedDto = { readonly orderId: string };

/** 在庫が足りず、注文を取り消した */
export type OrderCancelledDto = {
  readonly orderId: string;
  readonly shortProductCodes: readonly string[];
};

/** イベントの種類（type）と中身（data）の組 */
export type OrderingEventDto =
  | { readonly type: "OrderPlaced"; readonly data: OrderPlacedDto }
  | { readonly type: "BillableOrderPlaced"; readonly data: BillableOrderPlacedDto }
  | { readonly type: "OrderAcknowledgmentSent"; readonly data: OrderAcknowledgmentSentDto }
  | { readonly type: "OrderConfirmed"; readonly data: OrderConfirmedDto }
  | { readonly type: "OrderCancelled"; readonly data: OrderCancelledDto };
