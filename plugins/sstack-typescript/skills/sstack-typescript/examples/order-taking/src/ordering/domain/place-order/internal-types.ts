import type { NonEmptyArray } from "../../../lib/non-empty-array";
import type { Result } from "../../../lib/result";
import type { Address, CustomerInfo } from "../common/compound-types";
import type { OrderId, OrderLineId, OrderQuantity, ProductCode } from "../common/simple-types";
import type { ValidationError } from "../../../shared-kernel/validation";
import type {
  CheckAddressExists,
  CheckProductCodeExists,
  GetProductPrice,
  PlaceOrderEvent,
  PricedOrder,
  PricingError,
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
  /** 明細は1つ以上（明細のない注文は検証エラーにする） */
  readonly lines: NonEmptyArray<ValidatedOrderLine>;
};

// ルール5: 各ステップも関数の型として先に宣言する
// 依存を先に受け取り、データを受け取る関数を返す（カリー化）。

export type ValidateOrder = (
  checkProductCodeExists: CheckProductCodeExists,
  checkAddressExists: CheckAddressExists,
) => (order: UnvalidatedOrder) => Promise<Result<ValidatedOrder, ValidationError>>;

export type PriceOrder = (
  getProductPrice: GetProductPrice,
) => (order: ValidatedOrder) => Result<PricedOrder, PricingError>;

/** 保存と一緒に記録する（他のコンテキストに知らせる）イベントを作る */
export type CreateEvents = (order: PricedOrder) => readonly PlaceOrderEvent[];
