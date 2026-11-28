/// 他のコンテキストに公開する問い合わせ（Contracts の CatalogQueries）の実装。
/// 何を返すか（注文できる製品だけ）はドメインの findOrderable が決め、ここでは契約の形との変換だけを行う（ルール8・12）。
module Catalog.Infrastructure.CatalogContract

open Catalog.Contracts
open Catalog.Domain.Common

let queries (findOrderable: CatalogProductCode -> Product option) : CatalogQueries =
    { FindOrderableByCode =
        fun productCode ->
            match CatalogProductCode.create "ProductCode" productCode with
            | Ok code -> findOrderable code |> Option.map ProductMapping.toSummary
            | Error _ -> None // 形式が不正な製品コードの製品は存在しない
    }
