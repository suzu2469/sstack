namespace Inventory.Contracts

// 在庫コンテキストが外に公開するイベント。注文コンテキストはこれを受け取って注文を確定・取り消しする。
// ドメイン型は使わず、プリミティブとリストだけで表す。

type StockReservedDto = { OrderId: string }

type StockReservationFailedDto =
    { OrderId: string
      ShortProductCodes: string list }
