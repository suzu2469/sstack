// 「在庫の引き当て結果を注文に反映する」ワークフローの入口。フォルダーの外にはここから公開するものだけを見せる。

export type * from "./public-types";
export { applyStockReservation } from "./implementation";
