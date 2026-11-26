/// 誰が何を見てよいか、誰が何をしてよいかのポリシー（純粋関数）。
/// ワークフローだけでなく、薄いクエリ（Infrastructure の ProductQueries）からも必ずこれを通す（ルール11）。
module Catalog.Domain.Common.ProductAccessPolicy

/// 公開中の製品は誰でも見られる。非公開の製品はカタログ管理者だけが見られる
let canView (actor: Actor) (visibility: ProductVisibility) : bool =
    match visibility, actor with
    | Published, Anonymous
    | Published, Customer _
    | Published, CatalogAdmin _ -> true
    | Hidden, CatalogAdmin _ -> true
    | Hidden, Customer _
    | Hidden, Anonymous -> false

/// 注文できるのは公開中の製品だけ（他のコンテキストに公開する問い合わせで使う）
let isOrderable (visibility: ProductVisibility) : bool =
    match visibility with
    | Published -> true
    | Hidden -> false

/// 製品を登録・変更できるのはカタログ管理者だけ
let canManageProducts (actor: Actor) : bool =
    match actor with
    | CatalogAdmin _ -> true
    | Customer _
    | Anonymous -> false
