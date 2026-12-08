module Ordering.Domain.PlaceOrder.Implementation

open FsToolkit.ErrorHandling
open Ordering.Domain.Common
open SharedKernel

// ルール5: ワークフローは小さな関数のパイプライン
// Validate → Price → CreateEvents → Save（読み込み → 判断 → 保存）
// 保存まで終えてから値を返すので、呼び出し側が保存を忘れることはない（ルール7）。
// 確認メールはここでは送らない。保存（コミット）の後に、OrderPlaced を受けた AcknowledgeOrder が送る。
//
// 注意: 同じフィールド名を持つレコードが複数あるので（OrderId、ProductCode など）、
// レコードを作るときは { 型名.最初のフィールド = ... } と型名で修飾する。

// ---------------------------------------------------------------
// ステップ1: 検証
// ---------------------------------------------------------------

let private toCustomerInfo (info: UnvalidatedCustomerInfo) : Result<CustomerInfo, ValidationError> =
    result {
        let! firstName = String50.create "FirstName" info.FirstName
        let! lastName = String50.create "LastName" info.LastName
        let! email = EmailAddress.create "EmailAddress" info.EmailAddress

        return
            { CustomerInfo.Name = { PersonalName.FirstName = firstName; LastName = lastName }
              EmailAddress = email }
    }

let private toAddress (CheckedAddress address) : Result<Address, ValidationError> =
    result {
        let! line1 = String50.create "AddressLine1" address.AddressLine1
        let! line2 = String50.createOption "AddressLine2" address.AddressLine2
        let! city = String50.create "City" address.City
        let! zipCode = ZipCode.create "ZipCode" address.ZipCode

        return
            { Address.AddressLine1 = line1
              AddressLine2 = line2
              City = city
              ZipCode = zipCode }
    }

let private toValidationError error : ValidationError =
    match error with
    | AddressInvalidFormat -> { FieldName = "Address"; Message = "住所の形式が正しくありません" }
    | AddressNotFound -> { FieldName = "Address"; Message = "住所が見つかりません" }

let private toValidatedAddress
    (checkAddressExists: CheckAddressExists)
    (address: UnvalidatedAddress)
    : Async<Result<Address, ValidationError>> =
    asyncResult {
        let! checkedAddress = checkAddressExists address |> AsyncResult.mapError toValidationError
        let! validAddress = toAddress checkedAddress
        return validAddress
    }

let private toProductCode (checkProductCodeExists: CheckProductCodeExists) code =
    ProductCode.create "ProductCode" code
    |> Result.bind (fun productCode ->
        if checkProductCodeExists productCode then
            Ok productCode
        else
            Error
                { FieldName = "ProductCode"
                  Message = $"存在しない製品です: {ProductCode.value productCode}" })

let private toValidatedOrderLine
    (checkProductCodeExists: CheckProductCodeExists)
    (line: UnvalidatedOrderLine)
    : Result<ValidatedOrderLine, ValidationError> =
    result {
        let! orderLineId = OrderLineId.create "OrderLineId" line.OrderLineId
        let! productCode = toProductCode checkProductCodeExists line.ProductCode
        let! quantity = OrderQuantity.create "Quantity" productCode line.Quantity

        return
            { ValidatedOrderLine.OrderLineId = orderLineId
              ProductCode = productCode
              Quantity = quantity }
    }

// 明細が1つもない注文は検証エラー（受け付けると、在庫の引き当てが検証エラーになり、注文が引き当て待ちのまま残る）。
// 1つ以上あれば、ここで NonEmptyList にする（この後のステップは、明細が空の場合を考えなくてよい）
let private ensureLines (lines: UnvalidatedOrderLine list) : Result<NonEmptyList<UnvalidatedOrderLine>, ValidationError> =
    lines
    |> NonEmptyList.ofList
    |> Result.requireSome { FieldName = "Lines"; Message = "注文の明細を1つ以上指定してください" }

let internal validateOrder: ValidateOrder =
    fun checkProductCodeExists checkAddressExists order ->
        asyncResult {
            let! orderId = OrderId.create "OrderId" order.OrderId
            let! customerInfo = toCustomerInfo order.CustomerInfo
            let! shippingAddress = toValidatedAddress checkAddressExists order.ShippingAddress
            let! billingAddress = toValidatedAddress checkAddressExists order.BillingAddress
            let! unvalidatedLines = ensureLines order.Lines

            let! lines =
                unvalidatedLines
                |> NonEmptyList.traverseResultM (toValidatedOrderLine checkProductCodeExists)

            return
                { ValidatedOrder.OrderId = orderId
                  CustomerInfo = customerInfo
                  ShippingAddress = shippingAddress
                  BillingAddress = billingAddress
                  Lines = lines }
        }

// ---------------------------------------------------------------
// ステップ2: 価格計算（純粋関数）
// ---------------------------------------------------------------

let private toPricingError (error: ValidationError) =
    PricingError $"{error.FieldName}: {error.Message}"

let private priceOrderLine
    (getProductPrice: GetProductPrice)
    (line: ValidatedOrderLine)
    : Result<PricedOrderLine, PricingError> =
    result {
        let! linePrice =
            getProductPrice line.ProductCode
            |> Price.multiply (OrderQuantity.value line.Quantity)
            |> Result.mapError toPricingError

        return
            { PricedOrderLine.OrderLineId = line.OrderLineId
              ProductCode = line.ProductCode
              Quantity = line.Quantity
              LinePrice = linePrice }
    }

let internal priceOrder: PriceOrder =
    fun getProductPrice order ->
        result {
            let! lines = order.Lines |> NonEmptyList.traverseResultM (priceOrderLine getProductPrice)

            let! amountToBill =
                lines
                |> NonEmptyList.map (fun line -> line.LinePrice)
                |> NonEmptyList.toList
                |> BillingAmount.sumPrices
                |> Result.mapError toPricingError

            return
                { PricedOrder.OrderId = order.OrderId
                  CustomerInfo = order.CustomerInfo
                  ShippingAddress = order.ShippingAddress
                  BillingAddress = order.BillingAddress
                  AmountToBill = amountToBill
                  Lines = lines }
        }

// ---------------------------------------------------------------
// ステップ3: イベントの作成（純粋関数）
// ---------------------------------------------------------------

let internal createEvents: CreateEvents =
    fun pricedOrder ->
        let billingEvent: BillableOrderPlaced =
            { OrderId = pricedOrder.OrderId
              BillingAddress = pricedOrder.BillingAddress
              AmountToBill = pricedOrder.AmountToBill }

        [ yield OrderPlaced pricedOrder

          if BillingAmount.value pricedOrder.AmountToBill > 0m then
              yield BillableOrderPlaced billingEvent ]

// ---------------------------------------------------------------
// ワークフロー全体: 読み込み → 判断 → 保存
// 依存を先に受け取り、PlaceOrderWorkflow を返す。合成ルートで部分適用する。
// ---------------------------------------------------------------

let placeOrder
    (checkProductCodeExists: CheckProductCodeExists)
    (checkAddressExists: CheckAddressExists)
    (getProductPrice: GetProductPrice)
    (savePlacedOrder: SavePlacedOrder)
    : PlaceOrderWorkflow =
    fun unvalidatedOrder ->
        asyncResult {
            let! validatedOrder =
                validateOrder checkProductCodeExists checkAddressExists unvalidatedOrder
                |> AsyncResult.mapError PlaceOrderError.Validation

            let! pricedOrder = priceOrder getProductPrice validatedOrder |> Result.mapError PlaceOrderError.Pricing

            // 業務ルール: 受け付けた注文は、在庫の引き当てを待つ状態から始まる（ルール15）
            let events = createEvents pricedOrder
            do! savePlacedOrder (PendingStock pricedOrder) events |> Async.map Ok
            return events
        }
