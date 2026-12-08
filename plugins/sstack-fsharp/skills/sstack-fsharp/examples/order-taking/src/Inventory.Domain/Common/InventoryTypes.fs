namespace Inventory.Domain.Common

open SharedKernel

// 在庫コンテキストの型。注文やカタログの製品コードとは別物（ルール12: 意図的な重複）。

/// 在庫の製品コード
type StockProductCode = private StockProductCode of string

module StockProductCode =
    let value (StockProductCode s) = s

    let create fieldName input =
        ConstrainedType.createLike fieldName StockProductCode @"^(W\d{4}|G\d{3})$" input

/// 在庫の数量（0〜1000000。製品の単位: ウィジェットは個数、ギズモは kg）
type StockQuantity = private StockQuantity of decimal

/// 引き当てる数量（0 より大きく 1000000 以下。製品の単位: ウィジェットは個数、ギズモは kg）。
/// 0 は受け付けない（引き当てるものがないのに、引き当てたことにしない）。ギズモの 0.05 kg なども受け付ける
type ReservationQuantity = private ReservationQuantity of decimal

module ReservationQuantity =
    let value (ReservationQuantity v) = v

    let create fieldName (input: decimal) : Result<ReservationQuantity, ValidationError> =
        if input <= 0m then
            Error { FieldName = fieldName; Message = "0より大きい数量を入力してください" }
        elif input > 1000000m then
            Error { FieldName = fieldName; Message = "1000000以下で入力してください" }
        else
            Ok(ReservationQuantity input)

/// 製品ごとに、引き当てる数量を合計したもの（必要な数量）。
/// 明細を合計するので 1000000 を超えることがある（そのときは、どの在庫でも足りない）
type RequiredQuantity = private RequiredQuantity of decimal

module RequiredQuantity =
    let value (RequiredQuantity v) = v

    let total (quantities: ReservationQuantity list) =
        RequiredQuantity(quantities |> List.sumBy ReservationQuantity.value)

module StockQuantity =
    let value (StockQuantity v) = v

    let create fieldName input =
        ConstrainedType.createDecimal fieldName StockQuantity 0m 1000000m input

    /// 在庫（available）が、必要な数量（required）に足りないか
    let isShortOf (required: RequiredQuantity) (available: StockQuantity) =
        value available < RequiredQuantity.value required

    /// 引き当てた後の在庫。足りることを isShortOf で確かめてから呼ぶ（足りなければ 0）
    let remainingAfter (reserved: RequiredQuantity) (available: StockQuantity) =
        StockQuantity(max (value available - RequiredQuantity.value reserved) 0m)

/// 引き当ての対象の注文（注文コンテキストの OrderId を、在庫の言葉で表したもの）
type OrderReference = private OrderReference of string

module OrderReference =
    let value (OrderReference s) = s

    let create fieldName input =
        ConstrainedType.createString fieldName OrderReference 50 input
