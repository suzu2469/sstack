module OrderTaking.Tests.CatalogTests

open Xunit
open Catalog.Domain.Common
open Catalog.Domain.RegisterProduct
open Catalog.Domain.QuotePrice

// カタログのワークフローとポリシーのテスト。依存はラムダで渡す

let private orFail result =
    match result with
    | Ok value -> value
    | Error error -> failwith $"テストデータが不正です: %A{error}"

let private admin = CatalogAdmin(UserId.create "UserId" "admin-1" |> orFail)
let private shopper = Customer(UserId.create "UserId" "user-1" |> orFail)

let private createProduct code unitPrice published : Product =
    { Product.Code = CatalogProductCode.create "ProductCode" code |> orFail
      Name = ProductName.create "Name" $"製品 {code}" |> orFail
      UnitPrice = UnitPrice.create "UnitPrice" unitPrice |> orFail
      Visibility = if published then Published else Hidden }

// ---- ポリシー ----

[<Fact>]
let ``非公開の製品はカタログ管理者だけが見られる`` () =
    Assert.True(ProductAccessPolicy.canView admin Hidden)
    Assert.False(ProductAccessPolicy.canView shopper Hidden)
    Assert.False(ProductAccessPolicy.canView Anonymous Hidden)
    Assert.True(ProductAccessPolicy.canView Anonymous Published)

// ---- 薄いクエリ ----

[<Fact>]
let ``一覧には操作している人が見てよい製品だけが出る`` () =
    let products = [ createProduct "W1234" 10m true; createProduct "G999" 50m false ]
    let codes (list: Product list) = list |> List.map (fun p -> CatalogProductCode.value p.Code)

    Assert.Equal<string list>([ "W1234" ], Catalog.Domain.ProductQueries.listVisible (fun () -> products) shopper |> codes)
    Assert.Equal<string list>([ "W1234"; "G999" ], Catalog.Domain.ProductQueries.listVisible (fun () -> products) admin |> codes)

[<Fact>]
let ``非公開の製品は顧客には見つからない扱いになる`` () =
    let hidden = createProduct "G999" 50m false
    let findVisible = Catalog.Domain.ProductQueries.findVisible (fun code -> if code = hidden.Code then Some hidden else None)

    Assert.True(findVisible shopper hidden.Code |> Option.isNone)
    Assert.True(findVisible admin hidden.Code |> Option.isSome)

// ---- 製品の登録（コマンドのワークフロー） ----

let private registerProductWith (saved: ResizeArray<Product>) existingCodes =
    Catalog.Domain.RegisterProduct.Implementation.registerProduct
        (fun code -> List.contains (CatalogProductCode.value code) existingCodes)
        (fun product -> async { saved.Add product })

let private registerProduct existingCodes command =
    registerProductWith (ResizeArray()) existingCodes command |> Async.RunSynchronously

let private command actor code : RegisterProductCommand =
    { Actor = actor
      Product =
        { UnvalidatedProduct.ProductCode = code
          Name = "新しいウィジェット"
          UnitPrice = 12m
          Publish = false } }

[<Fact>]
let ``カタログ管理者なら登録でき_製品が保存されてイベントが返る`` () =
    let saved = ResizeArray()

    match registerProductWith saved [] (command admin "W9999") |> Async.RunSynchronously with
    | Ok registered ->
        Assert.Equal("W9999", CatalogProductCode.value registered.Product.Code)
        Assert.Equal(Hidden, registered.Product.Visibility)
        Assert.Equal(registered.Product, Assert.Single saved)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``顧客は登録できず_何も保存されない`` () =
    let saved = ResizeArray()

    match registerProductWith saved [] (command shopper "W9999") |> Async.RunSynchronously with
    | Error(RegisterProductError.NotAuthorized _) -> Assert.Empty saved
    | other -> failwith $"権限エラーになるはずでした: %A{other}"

[<Fact>]
let ``登録済みの製品コードは登録できない`` () =
    match registerProduct [ "W9999" ] (command admin "W9999") with
    | Error(RegisterProductError.DuplicateProductCode _) -> ()
    | other -> failwith $"重複エラーになるはずでした: %A{other}"

[<Fact>]
let ``製品コードの形式が不正なら検証エラー`` () =
    match registerProduct [] (command admin "X1") with
    | Error(RegisterProductError.Validation e) -> Assert.Equal("ProductCode", e.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// ---- 見積もり（クエリのワークフロー） ----

let private quotePrice (products: Product list) =
    Catalog.Domain.QuotePrice.Implementation.quotePrice (fun code ->
        products |> List.tryFind (fun p -> p.Code = code))

let private query actor (lines: (string * decimal) list) : QuotePriceQuery =
    { Actor = actor
      Lines =
        lines
        |> List.map (fun (code, quantity) ->
            { UnvalidatedQuoteLine.ProductCode = code
              Quantity = quantity }) }

[<Fact>]
let ``小計が1000以上なら5パーセント引き`` () =
    match quotePrice [ createProduct "W1234" 10m true ] (query shopper [ "W1234", 100m ]) with
    | Ok quote ->
        Assert.Equal(1000m, Money.value quote.Subtotal)
        Assert.Equal(50m, Money.value quote.Discount)
        Assert.Equal(950m, Money.value quote.Total)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``顧客には非公開の製品は見つからない扱いになる`` () =
    match quotePrice [ createProduct "G999" 50m false ] (query shopper [ "G999", 1m ]) with
    | Error(QuotePriceError.ProductNotFound _) -> ()
    | other -> failwith $"見つからない扱いになるはずでした: %A{other}"

[<Fact>]
let ``カタログ管理者は非公開の製品も見積もれる`` () =
    match quotePrice [ createProduct "G999" 50m false ] (query admin [ "G999", 2m ]) with
    | Ok quote -> Assert.Equal(100m, Money.value quote.Total)
    | Error error -> failwith $"成功するはずでした: %A{error}"

[<Fact>]
let ``見積もる製品が空なら検証エラー`` () =
    match quotePrice [] (query shopper []) with
    | Error(QuotePriceError.Validation e) -> Assert.Equal("Lines", e.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"
