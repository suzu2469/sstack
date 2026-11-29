namespace Ordering.Infrastructure

open System
open Ordering.Domain.Common
open Ordering.Domain.PlaceOrder
open Ordering.Domain.AcknowledgeOrder

// 外部サービスの仮実装。本番では DB や外部 API を呼ぶ実装に差し替える。
// 製品の情報は別のコンテキスト（カタログ）から取るので、ここではなく CatalogAdapter.fs にある。
// ドメイン側は関数の型しか知らないので、差し替えてもドメインは変わらない。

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
