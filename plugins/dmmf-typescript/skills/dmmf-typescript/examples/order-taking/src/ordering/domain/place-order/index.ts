// 「注文を受け付ける」ワークフローの入口。フォルダーの外にはここから公開するものだけを見せる。
// internal-types.ts（途中の状態の型）と implementation.ts は、フォルダーの外から直接 import しない。

export type * from "./public-types";
export { placeOrder } from "./implementation";
