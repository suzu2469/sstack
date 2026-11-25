namespace OrderTaking.Api

open System
open OrderTaking.Common
open OrderTaking.PlaceOrder

// インフラ層の仮実装。本番では DB や外部 API を呼ぶ実装に差し替える。
// ドメイン側は関数の型しか知らないので、差し替えてもドメインは変わらない。

module FakeProductCatalog =

    let private prices = Map [ "W1234", 10m; "W5678", 25m; "G123", 3.5m ]

    let exists: CheckProductCodeExists =
        fun productCode -> prices.ContainsKey(ProductCode.value productCode)

    // ドメインは「存在確認済みの製品の価格」を要求しているので、ここでの失敗はプログラミングエラー
    let getPrice: GetProductPrice =
        fun productCode ->
            match Price.create "Price" prices[ProductCode.value productCode] with
            | Ok price -> price
            | Error error -> failwith $"カタログの価格が不正です: {error}"

module FakeAddressService =

    let check: CheckAddressExists =
        fun address ->
            async {
                if String.IsNullOrWhiteSpace address.City then
                    return Error AddressNotFound
                else
                    return Ok(CheckedAddress address)
            }

module FakeEmailService =

    let send: SendOrderAcknowledgment =
        fun acknowledgment ->
            async {
                let (HtmlString letter) = acknowledgment.Letter
                printfn "[メール送信] %s: %s" (EmailAddress.value acknowledgment.EmailAddress) letter
                return Sent
            }
