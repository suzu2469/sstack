namespace OrderTaking.Api

open OrderTaking.Common
open OrderTaking.PlaceOrder
open OrderTaking.Catalog

/// 腐敗防止層（ルール12）。
/// カタログ コンテキストの公開 API（ProductQueries）を、注文コンテキストが宣言した関数の型に合わせて変換する。
/// 注文のドメインはカタログを知らず、カタログも注文を知らない。両者をつなぐのはここだけ。
/// カタログ側の契約が変わっても、直すのはこのモジュールだけで済む。
module CatalogAdapter =

    let checkProductCodeExists (store: ProductStore) : CheckProductCodeExists =
        fun productCode ->
            ProductQueries.findByCode store (ProductCode.value productCode) |> Option.isSome

    // 注文のドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    let getProductPrice (store: ProductStore) : GetProductPrice =
        fun productCode ->
            let code = ProductCode.value productCode

            match ProductQueries.findByCode store code with
            | Some product ->
                match Price.create "Price" product.UnitPrice with
                | Ok price -> price
                | Error error -> failwith $"カタログの価格が注文で扱える範囲外です: {error}"
            | None -> failwith $"存在確認済みのはずの製品が見つかりません: {code}"
