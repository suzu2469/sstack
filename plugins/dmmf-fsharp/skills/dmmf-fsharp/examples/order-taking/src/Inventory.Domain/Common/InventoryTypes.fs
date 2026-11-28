namespace Inventory.Domain.Common

open SharedKernel

// 在庫コンテキストの型。注文やカタログの製品コードとは別物（ルール12: 意図的な重複）。

/// 在庫の製品コード
type StockProductCode = private StockProductCode of string

module StockProductCode =
    let value (StockProductCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName StockProductCode @"^(W\d{4}|G\d{3})$" input

/// 在庫の数量（0以上。個数でも重さでもよい）
type StockQuantity = private StockQuantity of decimal

module StockQuantity =
    let value (StockQuantity v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName StockQuantity 0m 1000000m input

    let sum quantities =
        StockQuantity(quantities |> List.sumBy value)

    /// 在庫（available）が、必要な数量（required）に足りないか
    let isShortOf (required: StockQuantity) (available: StockQuantity) = value available < value required

    /// 引き当てた後の在庫。足りることを isShortOf で確かめてから呼ぶ（足りなければ 0）
    let remainingAfter (reserved: StockQuantity) (available: StockQuantity) =
        StockQuantity(max (value available - value reserved) 0m)

/// 引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの）
type OrderReference = private OrderReference of string

module OrderReference =
    let value (OrderReference s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName OrderReference 50 input
