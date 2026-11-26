import type { Result } from "../../../lib/result";
import type { Address, CustomerInfo } from "../common/compound-types";
import type { OrderId, OrderLineId, OrderQuantity, ProductCode } from "../common/simple-types";
import type { ValidationError } from "../../../shared-kernel/validation";
import type {
  CheckAddressExists,
  CheckProductCodeExists,
  CreateOrderAcknowledgmentLetter,
  GetProductPrice,
  OrderAcknowledgmentSent,
  PlaceOrderEvent,
  PricedOrder,
  PricingError,
  SendOrderAcknowledgment,
  UnvalidatedOrder,
} from "./public-types";

// ワークフローの中だけで使う型。このフォルダーの index.ts からは公開しない
// （フォルダーの外から import するとアーキテクチャテストで失敗する）。

// ルール4: ライフサイクルの状態ごとに別の型にする
// UnvalidatedOrder → ValidatedOrder → PricedOrder

export type ValidatedOrderLine = {
  readonly orderLineId: OrderLineId;
  readonly productCode: ProductCode;
  readonly quantity: OrderQuantity;
};

export type ValidatedOrder = {
  readonly orderId: OrderId;
  readonly customerInfo: CustomerInfo;
  readonly shippingAddress: Address;
  readonly billingAddress: Address;
  readonly lines: readonly ValidatedOrderLine[];
};

// ルール5: 各ステップも関数の型として先に宣言する（設計段階ではここまで書いて確認を取る）
// 依存を先に受け取り、データを受け取る関数を返す（カリー化）。

export type ValidateOrder = (
  checkProductCodeExists: CheckProductCodeExists,
  checkAddressExists: CheckAddressExists,
) => (order: UnvalidatedOrder) => Promise<Result<ValidatedOrder, ValidationError>>;

export type PriceOrder = (
  getProductPrice: GetProductPrice,
) => (order: ValidatedOrder) => Result<PricedOrder, PricingError>;

export type AcknowledgeOrder = (
  createLetter: CreateOrderAcknowledgmentLetter,
  sendAcknowledgment: SendOrderAcknowledgment,
) => (order: PricedOrder) => Promise<OrderAcknowledgmentSent | undefined>;

export type CreateEvents = (
  order: PricedOrder,
  acknowledgment: OrderAcknowledgmentSent | undefined,
) => readonly PlaceOrderEvent[];
