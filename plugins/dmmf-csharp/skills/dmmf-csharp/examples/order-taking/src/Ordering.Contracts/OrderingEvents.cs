namespace Ordering.Contracts;

// 注文コンテキストが外に公開するイベント。
// 請求や配送などの他のコンテキストは、このプロジェクトだけを参照してイベントを受け取る。
// ドメイン型（union や制約付きの型）は使わず、プリミティブとコレクションだけで表す。

public sealed record PricedOrderLineDto(string OrderLineId, string ProductCode, decimal Quantity, decimal LinePrice);

public sealed record OrderPlacedDto(string OrderId, decimal AmountToBill, IReadOnlyList<PricedOrderLineDto> Lines);

public sealed record BillableOrderPlacedDto(string OrderId, decimal AmountToBill);

public sealed record OrderAcknowledgmentSentDto(string OrderId, string EmailAddress);

/// <summary>イベントの種類（Type）と中身（Data）の組</summary>
public sealed record OrderingEventDto(string Type, object Data);
