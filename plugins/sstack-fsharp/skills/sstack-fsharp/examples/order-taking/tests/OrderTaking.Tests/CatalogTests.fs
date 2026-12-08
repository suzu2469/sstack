module OrderTaking.Tests.CatalogTests

open Xunit
open SharedKernel
open Catalog.Domain.Common
open Catalog.Domain.RegisterProduct
open Catalog.Domain.QuotePrice

// カタログのワークフローとポリシーのテスト。依存はラムダで渡す。
// 「仕様:」のコメントは、同じ場合を書いた形式仕様（docs/workflows/register-product.qnt、quote-price.qnt）のシナリオ（run）。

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

/// 保存の依存: 製品コードがまだ保存されていなければ追加し、保存されていれば何も変えずに「登録済み」と答える
let private addIfAbsent (saved: ResizeArray<Product>) : SaveProduct =
    fun product ->
        async {
            if saved |> Seq.exists (fun p -> p.Code = product.Code) then
                return SaveProductResult.AlreadyRegistered
            else
                saved.Add product
                return SaveProductResult.Added
        }

let private registerProductWith (saved: ResizeArray<Product>) existingCodes =
    Catalog.Domain.RegisterProduct.Implementation.registerProduct
        (fun code -> List.contains (CatalogProductCode.value code) existingCodes)
        (addIfAbsent saved)

let private register (workflow: RegisterProductWorkflow) command = workflow command |> Async.RunSynchronously

let private registerProduct existingCodes command =
    registerProductWith (ResizeArray()) existingCodes command |> Async.RunSynchronously

let private unvalidatedProduct code : UnvalidatedProduct =
    { UnvalidatedProduct.ProductCode = code
      Name = "新しいウィジェット"
      UnitPrice = 12m
      Publish = false }

let private command actor code : RegisterProductCommand =
    { Actor = actor
      Product = unvalidatedProduct code }

// 仕様: catalogAdminRegistersProductTest
[<Fact>]
let ``カタログ管理者なら登録でき_製品が保存されてイベントが返る`` () =
    let saved = ResizeArray()

    match register (registerProductWith saved []) (command admin "W9999") with
    | Ok registered ->
        Assert.Equal("W9999", CatalogProductCode.value registered.Product.Code)
        Assert.Equal(Hidden, registered.Product.Visibility)
        Assert.Equal(registered.Product, Assert.Single saved)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: publishedProductIsRegisteredAsPublishedTest
[<Fact>]
let ``公開すると指定すれば公開中で登録する`` () =
    let published =
        { (command admin "W9999") with Product = { (unvalidatedProduct "W9999") with Publish = true } }

    match registerProduct [] published with
    | Ok registered -> Assert.Equal(Published, registered.Product.Visibility)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: customerIsNotAuthorizedTest
[<Fact>]
let ``顧客は登録できず_何も保存されない`` () =
    let saved = ResizeArray()

    match register (registerProductWith saved []) (command shopper "W9999") with
    | Error(RegisterProductError.NotAuthorized _) -> Assert.Empty saved
    | other -> failwith $"権限エラーになるはずでした: %A{other}"

// 仕様: anonymousWithMalformedInputIsNotAuthorizedTest
[<Fact>]
let ``匿名なら入力が不正でも権限がないで終わる`` () =
    match registerProduct [] (command Anonymous "X1") with
    | Error(RegisterProductError.NotAuthorized _) -> ()
    | other -> failwith $"権限エラーになるはずでした: %A{other}"

// 仕様: malformedProductCodeIsValidationErrorTest
[<Fact>]
let ``製品コードの形式が不正なら検証エラーで_何も保存しない`` () =
    let saved = ResizeArray()

    match register (registerProductWith saved []) (command admin "X1") with
    | Error(RegisterProductError.Validation e) ->
        Assert.Equal("ProductCode", e.FieldName)
        Assert.Empty saved
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: malformedNameIsValidationErrorTest
[<Fact>]
let ``製品名が空か100文字を超えたら検証エラー`` () =
    for name in [ ""; String.replicate 101 "あ" ] do
        let invalid =
            { (command admin "W9999") with Product = { (unvalidatedProduct "W9999") with Name = name } }

        match registerProduct [] invalid with
        | Error(RegisterProductError.Validation e) -> Assert.Equal("Name", e.FieldName)
        | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: unitPriceOverLimitIsValidationErrorTest
[<Fact>]
let ``単価が1000を超えたら検証エラー`` () =
    let invalid =
        { (command admin "W9999") with Product = { (unvalidatedProduct "W9999") with UnitPrice = 1000.01m } }

    match registerProduct [] invalid with
    | Error(RegisterProductError.Validation e) -> Assert.Equal("UnitPrice", e.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: duplicateProductCodeIsRejectedTest
[<Fact>]
let ``登録済みの製品コードは登録できず_前の製品はそのまま`` () =
    let saved = ResizeArray()
    let workflow = registerProductWith saved [ "W9999" ]

    match register workflow (command admin "W9999") with
    | Error(RegisterProductError.DuplicateProductCode code) ->
        Assert.Equal("W9999", code)
        Assert.Empty saved
    | other -> failwith $"重複エラーになるはずでした: %A{other}"

// 仕様: lostRaceAtSaveIsDuplicateTest（ステップ3は通ったが、保存のときに同時に進んだ登録に先を越された）
[<Fact>]
let ``確かめた後に同じ製品コードが登録されていたら_保存のときに登録済みの製品コードで終わり_何も保存しない`` () =
    let saveAttempts = ResizeArray<Product>()

    let workflow =
        Catalog.Domain.RegisterProduct.Implementation.registerProduct
            (fun _ -> false) // ステップ3の時点では、まだ登録されていない
            (fun product ->
                async {
                    saveAttempts.Add product
                    return SaveProductResult.AlreadyRegistered // 保存のときには、別の登録が先に保存していた
                })

    match register workflow (command admin "W9999") with
    | Error(RegisterProductError.DuplicateProductCode code) ->
        Assert.Equal("W9999", code)
        Assert.Single saveAttempts |> ignore // 保存は試したが、追加はされていない（ProductRegistered も返らない）
    | other -> failwith $"重複エラーになるはずでした: %A{other}"

// 同じ場面を、本物の保存先（ProductStore）で確かめる。保存先は登録済みの製品を上書きしない
[<Fact>]
let ``保存先は登録済みの製品を上書きしない`` () =
    let store = Catalog.Infrastructure.ProductStore()
    let before = store.TryFind "W1234"

    let workflow =
        Catalog.Domain.RegisterProduct.Implementation.registerProduct
            (fun _ -> false) // 同時に進んだ登録に先を越された場面: ステップ3はすり抜ける
            (Catalog.Infrastructure.ProductStorage.saveProduct store)

    match register workflow (command admin "W1234") with
    | Error(RegisterProductError.DuplicateProductCode _) -> Assert.Equal(before, store.TryFind "W1234")
    | other -> failwith $"重複エラーになるはずでした: %A{other}"

// ---- 見積もり（クエリのワークフロー） ----

let private quotePrice (products: Product list) =
    Catalog.Domain.QuotePrice.Implementation.quotePrice (fun code ->
        products |> List.tryFind (fun p -> p.Code = code))

/// 見積もる明細だけを渡す（見積もりは誰が頼んでも同じなので、操作する人は入力にない）
let private query (lines: (string * decimal) list) : QuotePriceQuery =
    { QuotePriceQuery.Lines =
        lines
        |> List.map (fun (code, quantity) ->
            { UnvalidatedQuoteLine.ProductCode = code
              Quantity = quantity }) }

/// 検査で使うカタログ（quote-price.qnt の CATALOG と、ProductStore の初期データと同じ）
let private catalog =
    [ createProduct "W1234" 10m true
      createProduct "W5678" 25m true
      createProduct "G123" 3.5m true
      createProduct "G999" 50m false ]

let private amounts (quote: PriceQuote) =
    Money.value quote.Subtotal, Money.value quote.Discount, Money.value quote.Total

// 仕様: discountFromThresholdTest
[<Fact>]
let ``小計が1000以上なら5パーセント引き`` () =
    match quotePrice catalog (query [ "W1234", 100m ]) with
    | Ok quote ->
        Assert.Equal((1000m, 50m, 950m), amounts quote)
        let line = quote.Lines |> NonEmptyList.toList |> Assert.Single
        Assert.Equal(1000m, Money.value line.LineTotal)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: noDiscountBelowThresholdTest
[<Fact>]
let ``小計が1000未満なら割引はない`` () =
    match quotePrice catalog (query [ "W1234", 99m ]) with
    | Ok quote -> Assert.Equal((990m, 0m, 990m), amounts quote)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: discountIsRoundedDownTest
[<Fact>]
let ``割引の001未満は切り捨てる_小計100450なら割引は5022`` () =
    // 3.50 × 287 = 1004.50 → 5% は 50.225 → 50.22（四捨五入なら 50.23）
    match quotePrice catalog (query [ "G123", 287m ]) with
    | Ok quote -> Assert.Equal((1004.50m, 50.22m, 954.28m), amounts quote)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: documentRoundingExampleTest
[<Fact>]
let ``文書の例_小計123456なら割引は6172で合計は117284`` () =
    // 617.28 × 2 = 1234.56 → 5% は 61.728 → 61.72（四捨五入なら 61.73）
    match quotePrice [ createProduct "W1234" 617.28m true ] (query [ "W1234", 2m ]) with
    | Ok quote -> Assert.Equal((1234.56m, 61.72m, 1172.84m), amounts quote)
    | Error error -> failwith $"成功するはずでした: %A{error}"

// 仕様: emptyLinesIsValidationErrorTest
[<Fact>]
let ``見積もる製品が空なら検証エラー`` () =
    match quotePrice catalog (query []) with
    | Error(QuotePriceError.Validation e) -> Assert.Equal("Lines", e.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: malformedProductCodeIsValidationErrorTest
[<Fact>]
let ``見積もる製品コードの形式が不正なら検証エラー`` () =
    match quotePrice catalog (query [ "X1", 1m ]) with
    | Error(QuotePriceError.Validation e) -> Assert.Equal("ProductCode", e.FieldName)
    | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: quantityOutOfRangeIsValidationErrorTest
[<Fact>]
let ``見積もる数量が1から10000の範囲外なら検証エラー`` () =
    for quantity in [ 0m; 10001m ] do
        match quotePrice catalog (query [ "W1234", quantity ]) with
        | Error(QuotePriceError.Validation e) -> Assert.Equal("Quantity", e.FieldName)
        | other -> failwith $"検証エラーになるはずでした: %A{other}"

// 仕様: unknownProductIsNotFoundTest
[<Fact>]
let ``カタログにない製品は見つからない`` () =
    match quotePrice catalog (query [ "W0001", 1m ]) with
    | Error(QuotePriceError.ProductNotFound code) -> Assert.Equal("W0001", code)
    | other -> failwith $"見つからないはずでした: %A{other}"

// 仕様: hiddenProductIsNotFoundTest
[<Fact>]
let ``非公開の製品は誰が見積もっても_ない製品と同じく見つからない`` () =
    match quotePrice catalog (query [ "G999", 1m ]) with
    | Error(QuotePriceError.ProductNotFound code) -> Assert.Equal("G999", code)
    | other -> failwith $"見つからないはずでした: %A{other}"

// 仕様: hiddenProductIsNotFoundTest を、本物の組み立て（POST /products/quote が呼ぶもの）で確かめる。
// 見積もりの入力には操作する人がないので、カタログ管理者のヘッダーを付けて頼んでも、非公開の製品は見積もれない
[<Fact>]
let ``カタログ管理者が頼んでも非公開の製品は見積もれない`` () =
    let services = Catalog.Infrastructure.CatalogModule.compose ()

    // カタログ管理者には、一覧で非公開の製品が見える
    Assert.True(services.FindProduct admin (CatalogProductCode.create "ProductCode" "G999" |> orFail) |> Option.isSome)

    match services.QuotePrice(query [ "G999", 1m ]) with
    | Error(QuotePriceError.ProductNotFound code) -> Assert.Equal("G999", code)
    | other -> failwith $"見つからないはずでした: %A{other}"

// 仕様: hiddenProductAmongPublishedIsNotFoundTest
[<Fact>]
let ``公開中の製品と一緒でも_非公開の製品が1つあれば見積もりは出さない`` () =
    match quotePrice catalog (query [ "W1234", 1m; "G999", 1m ]) with
    | Error(QuotePriceError.ProductNotFound code) -> Assert.Equal("G999", code)
    | other -> failwith $"見つからないはずでした: %A{other}"
