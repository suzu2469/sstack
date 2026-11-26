using Catalog.Domain.Common;
using Microsoft.AspNetCore.Http;
using SharedKernel;

namespace Catalog.Infrastructure;

/// <summary>
/// リクエストから「操作している人」を作る。
/// 本番では認証（ClaimsPrincipal）から作る。ここでは仮に X-User-Id と X-Role ヘッダーを使う。
/// </summary>
internal static class ActorResolver
{
    public static Actor FromRequest(HttpRequest request)
    {
        if (UserId.Create("UserId", request.Headers["X-User-Id"].ToString()) is not Ok<UserId> { Value: var userId })
            return new Anonymous();

        return request.Headers["X-Role"].ToString() == "catalog-admin"
            ? new CatalogAdmin(userId)
            : new Customer(userId);
    }
}
