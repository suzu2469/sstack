// 流れは docs/workflows/place-order.md（ワークフローの文書）。型より先にそちらを読む。
import type { Result } from "../../../lib/result";
import type { Address } from "../common/compound-types";
import type { PendingStockOrder, PricedOrder } from "../common/order-lifecycle";
import type { BillingAmount, OrderId, Price, ProductCode } from "../common/simple-types";
import type { ValidationError } from "../../../shared-kernel/validation";

// =====================================================================
// 「注文を受け付ける」ワークフローの公開型
// 作業手順の1ステップ目では、このファイルと internal-types.ts だけを書いて確認を取る。
// =====================================================================

// ---- 入力: 未検証の注文 ----
// 外部から来たままの値なので、ここだけはプリミティブを許す。

export type UnvalidatedCustomerInfo = {
  readonly firstName: string;
  readonly lastName: string;
  readonly emailAddress: string;
};

export type UnvalidatedAddress = {
  readonly addressLine1: string;
  readonly addressLine2: string;
  readonly city: string;
  readonly zipCode: string;
};

export type UnvalidatedOrderLine = {
  readonly orderLineId: string;
  readonly productCode: string;
  readonly quantity: number;
};

export type UnvalidatedOrder = {
  readonly orderId: string;
  readonly customerInfo: UnvalidatedCustomerInfo;
  readonly shippingAddress: UnvalidatedAddress;
  readonly billingAddress: UnvalidatedAddress;
  readonly lines: readonly UnvalidatedOrderLine[];
};

// ---- 価格計算済みの注文（common/order-lifecycle.ts にある。イベントに載せるので、ここからも公開する） ----

export type { PricedOrder, PricedOrderLine } from "../common/order-lifecycle";

// ---- 出力: ドメインイベント ----

export type OrderPlaced = PricedOrder;

export type BillableOrderPlaced = {
  readonly orderId: OrderId;
  readonly billingAddress: Address;
  readonly amountToBill: BillingAmount;
};

// 確認メールは、OrderPlaced を受けて動く別のワークフロー（acknowledge-order）が送る。
// 外の世界への副作用で区切ってワークフローを分ける（本の「長く続くワークフロー」の考え方）。
export type PlaceOrderEvent =
  | { readonly kind: "OrderPlaced"; readonly order: OrderPlaced }
  | { readonly kind: "BillableOrderPlaced"; readonly billable: BillableOrderPlaced };

// ---- エラー ----

export type PricingError = { readonly kind: "PricingError"; readonly message: string };

export type PlaceOrderError =
  | { readonly kind: "Validation"; readonly error: ValidationError }
  | { readonly kind: "Pricing"; readonly error: PricingError };

// ---- ワークフロー本体の型 ----
// 読み込み → 判断 → 保存までをワークフローが行う（ルール7）。I/O はすべて下の依存の関数を通す。
// ドメインのエラーは Result で返す。Promise が reject するのはインフラの障害（保存の失敗など）だけ（ルール6）。

export type PlaceOrderWorkflow = (
  order: UnvalidatedOrder,
) => Promise<Result<readonly PlaceOrderEvent[], PlaceOrderError>>;

// ---- 依存（I/O）: 関数の型として定義し、合成ルートから渡す（ルール7） ----

export type CheckProductCodeExists = (productCode: ProductCode) => boolean;

/** 住所確認サービスで確認済みの住所（意味を区別するための包み。制約はない） */
export type CheckedAddress = { readonly kind: "CheckedAddress"; readonly address: UnvalidatedAddress };

export type AddressValidationError = "AddressInvalidFormat" | "AddressNotFound";

export type CheckAddressExists = (
  address: UnvalidatedAddress,
) => Promise<Result<CheckedAddress, AddressValidationError>>;

export type GetProductPrice = (productCode: ProductCode) => Price;

/**
 * 受け付けた注文（在庫の引き当て待ち）と、他のコンテキストに知らせるイベントを、まとめて保存する。
 * 全部保存されるか、何も保存されないかのどちらか（infrastructure がトランザクションとアウトボックスで実装する。ルール15）。
 */
export type SavePlacedOrder = (order: PendingStockOrder, events: readonly PlaceOrderEvent[]) => Promise<void>;

/** ワークフローが必要とする依存の一覧。合成ルートで一度に渡す */
export type PlaceOrderDependencies = {
  readonly checkProductCodeExists: CheckProductCodeExists;
  readonly checkAddressExists: CheckAddressExists;
  readonly getProductPrice: GetProductPrice;
  readonly savePlacedOrder: SavePlacedOrder;
};
