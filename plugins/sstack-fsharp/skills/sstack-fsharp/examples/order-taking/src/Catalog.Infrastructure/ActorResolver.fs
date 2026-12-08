/// リクエストから「操作している人」を作る。
/// 本番では認証（ClaimsPrincipal）から作る。ここでは仮に X-User-Id と X-Role ヘッダーを使う。
module Catalog.Infrastructure.ActorResolver

open Microsoft.AspNetCore.Http
open Catalog.Domain.Common

let fromRequest (request: HttpRequest) : Actor =
    match UserId.create "UserId" (request.Headers["X-User-Id"].ToString()) with
    | Error _ -> Anonymous
    | Ok userId ->
        if request.Headers["X-Role"].ToString() = "catalog-admin" then
            CatalogAdmin userId
        else
            Customer userId
