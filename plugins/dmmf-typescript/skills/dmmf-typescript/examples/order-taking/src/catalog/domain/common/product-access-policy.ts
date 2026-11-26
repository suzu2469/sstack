import type { Actor, ProductVisibility } from "./catalog-types";

// 誰が何を見てよいか、誰が何をしてよいかのポリシー（純粋関数）。
// ワークフローだけでなく、薄いクエリ（infrastructure の product-queries.ts）からも必ずこれを通す（ルール11）。

export const ProductAccessPolicy = {
  /** 公開中の製品は誰でも見られる。非公開の製品はカタログ管理者だけが見られる */
  canView: (actor: Actor, visibility: ProductVisibility): boolean => {
    switch (visibility) {
      case "Published":
        return true;
      case "Hidden":
        return ProductAccessPolicy.canManageProducts(actor);
    }
  },

  /** 注文できるのは公開中の製品だけ（他のコンテキストに公開する問い合わせで使う） */
  isOrderable: (visibility: ProductVisibility): boolean => {
    switch (visibility) {
      case "Published":
        return true;
      case "Hidden":
        return false;
    }
  },

  /** 製品を登録・変更できるのはカタログ管理者だけ */
  canManageProducts: (actor: Actor): boolean => {
    switch (actor.kind) {
      case "CatalogAdmin":
        return true;
      case "Customer":
      case "Anonymous":
        return false;
    }
  },
} as const;
