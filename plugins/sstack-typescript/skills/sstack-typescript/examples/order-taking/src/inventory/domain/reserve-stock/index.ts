// 「在庫を引き当てる」ワークフローの入口。フォルダーの外にはここから公開するものだけを見せる。

export type * from "./public-types";
export { reserveStock } from "./implementation";
