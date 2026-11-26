using System.Diagnostics;

namespace Catalog.Domain.Common;

/// <summary>
/// 誰が何を見てよいか、誰が何をしてよいかのポリシー（純粋関数）。
/// ワークフローだけでなく、薄いクエリ（Infrastructure の ProductQueries）からも必ずこれを通す（ルール11）。
/// </summary>
public static class ProductAccessPolicy
{
    /// <summary>公開中の製品は誰でも見られる。非公開の製品はカタログ管理者だけが見られる</summary>
    public static bool CanView(Actor actor, ProductVisibility visibility) => visibility switch
    {
        Published => true,
        Hidden => actor switch
        {
            CatalogAdmin => true,
            Customer => false,
            Anonymous => false,
            null => throw new UnreachableException(),
        },
        null => throw new UnreachableException(),
    };

    /// <summary>注文できるのは公開中の製品だけ（他のコンテキストに公開する問い合わせで使う）</summary>
    public static bool IsOrderable(ProductVisibility visibility) => visibility switch
    {
        Published => true,
        Hidden => false,
        null => throw new UnreachableException(),
    };

    /// <summary>製品を登録・変更できるのはカタログ管理者だけ</summary>
    public static bool CanManageProducts(Actor actor) => actor switch
    {
        CatalogAdmin => true,
        Customer => false,
        Anonymous => false,
        null => throw new UnreachableException(),
    };
}
