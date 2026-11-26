namespace Inventory.Contracts;

// 在庫コンテキストが外に公開するイベント。注文コンテキストはこれを受け取って注文を確定・取り消しする。
// ドメイン型は使わず、プリミティブとコレクションだけで表す。

public sealed record StockReservedDto(string OrderId);

public sealed record StockReservationFailedDto(string OrderId, IReadOnlyList<string> ShortProductCodes);
