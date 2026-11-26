// 「製品を登録する」ワークフローの入口。フォルダーの外にはここから公開するものだけを見せる。

export type * from "./public-types";
export { registerProduct } from "./implementation";
