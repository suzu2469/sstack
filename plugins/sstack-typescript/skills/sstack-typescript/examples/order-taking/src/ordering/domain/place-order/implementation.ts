import { isNonEmpty, type NonEmptyArray } from "../../../lib/non-empty-array";
import { err, mapError, ok, traverseNonEmpty, type Result } from "../../../lib/result";
import type { Address, CustomerInfo } from "../common/compound-types";
import {
  BillingAmount,
  EmailAddress,
  OrderId,
  OrderLineId,
  OrderQuantity,
  Price,
  ProductCode,
  String50,
  ZipCode,
} from "../common/simple-types";
import type { ValidationError } from "../../../shared-kernel/validation";
import type {
  CreateEvents,
  PriceOrder,
  ValidatedOrderLine,
  ValidateOrder,
} from "./internal-types";
import type {
  AddressValidationError,
  BillableOrderPlaced,
  CheckAddressExists,
  CheckedAddress,
  CheckProductCodeExists,
  GetProductPrice,
  PlaceOrderDependencies,
  PlaceOrderEvent,
  PlaceOrderWorkflow,
  PricedOrderLine,
  PricingError,
  UnvalidatedAddress,
  UnvalidatedCustomerInfo,
  UnvalidatedOrderLine,
} from "./public-types";

// ルール5: ワークフローは小さな関数のパイプライン
// Validate → Price → CreateEvents → Save
//
// Result の合成は「失敗なら早期リターン」で書く（F# の let! に当たる）:
//   const x = create(...);
//   if (!x.ok) return x;   // ここで x は失敗の型に絞り込まれるので、そのまま返せる
// 例外で抜けたり、Result を無視したりしない。

// ---------------------------------------------------------------
// ステップ1: 検証
// ---------------------------------------------------------------

const toCustomerInfo = (info: UnvalidatedCustomerInfo): Result<CustomerInfo, ValidationError> => {
  const firstName = String50.create("FirstName", info.firstName);
  if (!firstName.ok) return firstName;
  const lastName = String50.create("LastName", info.lastName);
  if (!lastName.ok) return lastName;
  const emailAddress = EmailAddress.create("EmailAddress", info.emailAddress);
  if (!emailAddress.ok) return emailAddress;

  return ok({
    name: { firstName: firstName.value, lastName: lastName.value },
    emailAddress: emailAddress.value,
  });
};

const toAddress = ({ address }: CheckedAddress): Result<Address, ValidationError> => {
  const addressLine1 = String50.create("AddressLine1", address.addressLine1);
  if (!addressLine1.ok) return addressLine1;
  const addressLine2 = String50.createOptional("AddressLine2", address.addressLine2);
  if (!addressLine2.ok) return addressLine2;
  const city = String50.create("City", address.city);
  if (!city.ok) return city;
  const zipCode = ZipCode.create("ZipCode", address.zipCode);
  if (!zipCode.ok) return zipCode;

  return ok({
    addressLine1: addressLine1.value,
    addressLine2: addressLine2.value,
    city: city.value,
    zipCode: zipCode.value,
  });
};

const toValidationError = (error: AddressValidationError): ValidationError => {
  switch (error) {
    case "AddressInvalidFormat":
      return { fieldName: "Address", message: "住所の形式が正しくありません" };
    case "AddressNotFound":
      return { fieldName: "Address", message: "住所が見つかりません" };
  }
};

const toValidatedAddress =
  (checkAddressExists: CheckAddressExists) =>
  async (address: UnvalidatedAddress): Promise<Result<Address, ValidationError>> => {
    const checkedAddress = mapError(toValidationError)(await checkAddressExists(address));
    if (!checkedAddress.ok) return checkedAddress;
    return toAddress(checkedAddress.value);
  };

const toProductCode =
  (checkProductCodeExists: CheckProductCodeExists) =>
  (code: string): Result<ProductCode, ValidationError> => {
    const productCode = ProductCode.create("ProductCode", code);
    if (!productCode.ok) return productCode;
    return checkProductCodeExists(productCode.value)
      ? productCode
      : err({
          fieldName: "ProductCode",
          message: `存在しない製品です: ${ProductCode.value(productCode.value)}`,
        });
  };

const toValidatedOrderLine =
  (checkProductCodeExists: CheckProductCodeExists) =>
  (line: UnvalidatedOrderLine): Result<ValidatedOrderLine, ValidationError> => {
    const orderLineId = OrderLineId.create("OrderLineId", line.orderLineId);
    if (!orderLineId.ok) return orderLineId;
    const productCode = toProductCode(checkProductCodeExists)(line.productCode);
    if (!productCode.ok) return productCode;
    const quantity = OrderQuantity.create("Quantity", productCode.value, line.quantity);
    if (!quantity.ok) return quantity;

    return ok({
      orderLineId: orderLineId.value,
      productCode: productCode.value,
      quantity: quantity.value,
    });
  };

// 明細が1つもない注文は受け付けない（受け付けると、OrderPlaced を受けた在庫の引き当てが検証エラーになり、
// 注文が引き当て待ちのまま残る）。住所の確認の後、明細ごとの検証の前に確かめる
const ensureHasLines = (
  lines: readonly UnvalidatedOrderLine[],
): Result<NonEmptyArray<UnvalidatedOrderLine>, ValidationError> =>
  isNonEmpty(lines) ? ok(lines) : err({ fieldName: "Lines", message: "明細を1つ以上指定してください" });

const validateOrder: ValidateOrder = (checkProductCodeExists, checkAddressExists) => async (order) => {
  const orderId = OrderId.create("OrderId", order.orderId);
  if (!orderId.ok) return orderId;
  const customerInfo = toCustomerInfo(order.customerInfo);
  if (!customerInfo.ok) return customerInfo;
  const shippingAddress = await toValidatedAddress(checkAddressExists)(order.shippingAddress);
  if (!shippingAddress.ok) return shippingAddress;
  const billingAddress = await toValidatedAddress(checkAddressExists)(order.billingAddress);
  if (!billingAddress.ok) return billingAddress;
  const unvalidatedLines = ensureHasLines(order.lines);
  if (!unvalidatedLines.ok) return unvalidatedLines;
  const lines = traverseNonEmpty(unvalidatedLines.value, toValidatedOrderLine(checkProductCodeExists));
  if (!lines.ok) return lines;

  return ok({
    orderId: orderId.value,
    customerInfo: customerInfo.value,
    shippingAddress: shippingAddress.value,
    billingAddress: billingAddress.value,
    lines: lines.value,
  });
};

// ---------------------------------------------------------------
// ステップ2: 価格計算（純粋関数）
// ---------------------------------------------------------------

const toPricingError = (error: ValidationError): PricingError => ({
  kind: "PricingError",
  message: `${error.fieldName}: ${error.message}`,
});

const priceOrderLine =
  (getProductPrice: GetProductPrice) =>
  (line: ValidatedOrderLine): Result<PricedOrderLine, PricingError> => {
    const linePrice = mapError(toPricingError)(
      Price.multiply(OrderQuantity.value(line.quantity), getProductPrice(line.productCode)),
    );
    if (!linePrice.ok) return linePrice;

    return ok({
      orderLineId: line.orderLineId,
      productCode: line.productCode,
      quantity: line.quantity,
      linePrice: linePrice.value,
    });
  };

const priceOrder: PriceOrder = (getProductPrice) => (order) => {
  const lines = traverseNonEmpty(order.lines, priceOrderLine(getProductPrice));
  if (!lines.ok) return lines;
  const amountToBill = mapError(toPricingError)(
    BillingAmount.sumPrices(lines.value.map((line) => line.linePrice)),
  );
  if (!amountToBill.ok) return amountToBill;

  return ok({
    orderId: order.orderId,
    customerInfo: order.customerInfo,
    shippingAddress: order.shippingAddress,
    billingAddress: order.billingAddress,
    amountToBill: amountToBill.value,
    lines: lines.value,
  });
};

// ---------------------------------------------------------------
// ステップ3: イベントの作成（純粋関数）
// ---------------------------------------------------------------

const createEvents: CreateEvents = (pricedOrder) => {
  const billable: BillableOrderPlaced = {
    orderId: pricedOrder.orderId,
    billingAddress: pricedOrder.billingAddress,
    amountToBill: pricedOrder.amountToBill,
  };

  const orderPlaced: PlaceOrderEvent = { kind: "OrderPlaced", order: pricedOrder };
  const billableEvents: readonly PlaceOrderEvent[] =
    BillingAmount.value(pricedOrder.amountToBill) > 0 ? [{ kind: "BillableOrderPlaced", billable }] : [];

  return [orderPlaced, ...billableEvents];
};

// ---------------------------------------------------------------
// ワークフロー全体: 読み込み → 判断 → 保存
// 依存を先に受け取り、PlaceOrderWorkflow を返す。合成ルートで依存を渡して組み立てる。
// 保存まで終えてから値を返すので、呼び出し側が保存を忘れることはない。
// 確認メールはここでは送らない。保存（コミット）の後に、OrderPlaced を受けた acknowledge-order が送る。
// ---------------------------------------------------------------

export const placeOrder =
  (deps: PlaceOrderDependencies): PlaceOrderWorkflow =>
  async (unvalidatedOrder) => {
    const validatedOrder = await validateOrder(
      deps.checkProductCodeExists,
      deps.checkAddressExists,
    )(unvalidatedOrder);
    if (!validatedOrder.ok) return err({ kind: "Validation", error: validatedOrder.error });

    const pricedOrder = priceOrder(deps.getProductPrice)(validatedOrder.value);
    if (!pricedOrder.ok) return err({ kind: "Pricing", error: pricedOrder.error });

    // 業務ルール: 受け付けた注文は、在庫の引き当てを待つ状態から始まる（ルール15）
    const events = createEvents(pricedOrder.value);
    await deps.savePlacedOrder({ kind: "PendingStock", order: pricedOrder.value }, events);
    return ok(events);
  };
