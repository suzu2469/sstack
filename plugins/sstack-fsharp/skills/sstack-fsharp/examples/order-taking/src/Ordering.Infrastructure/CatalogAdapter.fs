namespace Ordering.Infrastructure

open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Catalog.Contracts

/// 腐敗防止層（ルール12）。
/// カタログ コンテキストの公開契約（Catalog.Contracts の CatalogQueries）を、
/// 注文コンテキストが宣言した関数の型（CheckProductCodeExists、GetProductPrice）に合わせて変換する。
/// 注文が参照するのはカタログの Contracts だけで、カタログの Domain や Infrastructure には依存しない。
/// カタログ側の契約が変わっても、直すのはこのモジュールだけで済む。
module CatalogAdapter =

    let checkProductCodeExists (catalog: CatalogQueries) : CheckProductCodeExists =
        fun productCode -> catalog.FindOrderableByCode(ProductCode.value productCode) |> Option.isSome

    // 注文のドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    let getProductPrice (catalog: CatalogQueries) : GetProductPrice =
        fun productCode ->
            let code = ProductCode.value productCode

            match catalog.FindOrderableByCode code with
            | Some product ->
                match Price.create "Price" product.UnitPrice with
                | Ok price -> price
                | Error error -> failwith $"カタログの価格が注文で扱える範囲外です: {error}"
            | None -> failwith $"存在確認済みのはずの製品が見つかりません: {code}"
