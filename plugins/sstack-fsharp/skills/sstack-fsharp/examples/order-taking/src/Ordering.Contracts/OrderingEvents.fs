namespace Ordering.Contracts

// 注文コンテキストが外に公開するイベント。
// 請求や配送などの他のコンテキストは、このプロジェクトだけを参照してイベントを受け取る。
// ドメイン型（判別共用体や制約付きの型）は使わず、プリミティブと配列だけで表す。

type PricedOrderLineDto =
    { OrderLineId: string
      ProductCode: string
      Quantity: decimal
      LinePrice: decimal }

type OrderPlacedDto =
    { OrderId: string
      AmountToBill: decimal
      Lines: PricedOrderLineDto array }

type BillableOrderPlacedDto =
    { OrderId: string
      AmountToBill: decimal }

type OrderAcknowledgmentSentDto =
    { OrderId: string
      EmailAddress: string }

/// イベントの種類（Type）と中身（Data）の組
type OrderingEventDto = { Type: string; Data: obj }

/// 注文が確定した（在庫を引き当て済み）
type OrderConfirmedDto = { OrderId: string }

/// 在庫が足りず、注文を取り消した
type OrderCancelledDto =
    { OrderId: string
      ShortProductCodes: string list }
