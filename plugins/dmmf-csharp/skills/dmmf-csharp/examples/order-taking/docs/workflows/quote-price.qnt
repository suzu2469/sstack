// 見積もる（QuotePrice）の形式仕様
//
// 流れの説明は quote-price.md。型・ステップの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck quote-price.qnt
//   quint test quote-price.qnt
//   quint run quote-price.qnt --max-steps=5 --max-samples=3000
//
// クエリの仕様について:
// - 見積もりはクエリなので、何も保存せず、イベントも出さない。コマンドの仕様（place-order.qnt）のような
//   「保存される状態の遷移」はない。
// - そこで、読むだけのカタログ（products）を var にし、1回の見積もりを1つの action にして、返した結果を
//   検査のための記録に残す。守る性質は「返す結果のルール」と「見積もってもカタログは変わらない」の2種類になる。
// - 結果の型（PriceQuote）にイベントはないので、イベントを出さないことは型で決まる。アウトボックスの var は置かない。
//
// 仕様に書いたこと / 書かなかったこと:
// - 文字列の形式（製品コードの「W + 数字4桁」など）は Quint では書けない。制約付きの型（文書の data）が受け持つので、
//   ここでは「形式が正しいか」だけを区別する（MalformedProductCode）。
// - 数量の「整数」の条件は書けない（Quint の数は整数だけ）。範囲（1〜10000）だけを書く。
// - 金額は 0.01 単位の整数で表す（単価の上限 1000 → 100000、割引が付く小計 1000 → 100000）。
// - 割引（小計の5%）は 0.01 単位に四捨五入する。文書には丸め方がないので、実装（Money.percent）に合わせた。
// - 前提: 見積もりの間にカタログは変わらない。カタログを変えるのは「製品を登録する」（register-product.qnt）で、
//   カタログの製品はそこで検証済み（単価 0〜1000）とする。
module quotePrice {

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  type UserId = int

  /// 操作する人（Actor）= 匿名 OR 顧客（ユーザー ID） OR カタログ管理者（ユーザー ID）
  type Actor = Anonymous | Customer(UserId) | CatalogAdmin(UserId)

  /// 製品コード（CatalogProductCode）= W + 数字4桁 OR G + 数字3桁（中身は数字の部分）
  type CatalogProductCode = WidgetCode(int) | GizmoCode(int)

  /// 外から来た製品コード。形式が正しければ製品コードとして読める
  type UnvalidatedProductCode = ProductCodeText(CatalogProductCode) | MalformedProductCode

  /// 製品名（ProductName）
  type ProductName = str

  /// 公開範囲（ProductVisibility）= 公開中（Published）OR 非公開（Hidden）
  type ProductVisibility = Published | Hidden

  /// 製品（Product）。単価は 0.01 単位
  type Product = { code: CatalogProductCode, name: ProductName, unitPrice: int, visibility: ProductVisibility }

  /// 見積もる明細（製品コード AND 数量）
  type UnvalidatedQuoteLine = { productCode: UnvalidatedProductCode, quantity: int }

  /// 入力: 操作する人 AND 見積もる明細のリスト（QuotePriceQuery）
  type QuotePriceQuery = { actor: Actor, lines: List[UnvalidatedQuoteLine] }

  /// 見積もりの明細（QuoteLine）= 製品コード AND 製品名 AND 数量 AND 明細金額
  type QuoteLine = { productCode: CatalogProductCode, name: ProductName, quantity: int, lineTotal: int }

  /// 見積もり（PriceQuote）= 見積もりの明細のリスト AND 小計 AND 割引 AND 合計
  type PriceQuote = { lines: List[QuoteLine], subtotal: int, discount: int, total: int }

  /// 失敗: 検証エラー（ValidationError）OR 製品が見つからない（ProductNotFound。どの製品コードか）
  type QuotePriceError = ValidationError | ProductNotFound(CatalogProductCode)

  pure val MIN_QUANTITY = 1
  pure val MAX_QUANTITY = 10000
  /// 業務ルール: 小計が 1000 以上なら 5% 引き
  pure val DISCOUNT_THRESHOLD = 100000
  pure val DISCOUNT_PERCENT = 5

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 製品を読み込む（FindProduct。カタログ。ない製品のコードはキーにない）
    catalog: CatalogProductCode -> Product,
  }

  // =====================================================================
  // ステップ（substep）。文書と同じ名前・同じ順番
  // =====================================================================

  pure def traverse(items: List[a], f: a => Result[b, e]): Result[List[b], e] =
    items.foldl(Ok([]), (acc, element) => match acc {
      | Err(error) => Err(error)
      | Ok(done) => match f(element) {
        | Ok(value) => Ok(done.append(value))
        | Err(error) => Err(error)
      }
    })

  /// 公開中の製品は誰でも見られる。非公開の製品はカタログ管理者だけが見られる（ProductAccessPolicy.canView）
  pure def canView(actor: Actor, visibility: ProductVisibility): bool =
    match visibility {
      | Published => true
      | Hidden => match actor {
        | CatalogAdmin(_) => true
        | Customer(_) => false
        | Anonymous => false
      }
    }

  /// ステップ1: 明細が1つ以上あるかを確かめる。なければ検証エラー
  pure def ensureNotEmpty(lines: List[UnvalidatedQuoteLine]): Result[List[UnvalidatedQuoteLine], QuotePriceError] =
    if (lines.length() > 0) Ok(lines) else Err(ValidationError)

  /// 数量（1〜10000）を検証する
  pure def toQuoteQuantity(quantity: int): Result[int, QuotePriceError] =
    if (MIN_QUANTITY <= quantity and quantity <= MAX_QUANTITY) Ok(quantity) else Err(ValidationError)

  /// 製品を読み込む（FindProduct）。ない、または操作する人が見てよくなければ、製品が見つからない
  pure def findVisibleProduct(deps: Dependencies, actor: Actor, code: CatalogProductCode): Result[Product, QuotePriceError] =
    if (not(deps.catalog.keys().contains(code))) Err(ProductNotFound(code))
    else if (not(canView(actor, deps.catalog.get(code).visibility))) Err(ProductNotFound(code))
    else Ok(deps.catalog.get(code))

  /// ステップ2（明細ごと）: 製品コード → 数量を検証し、製品を読み込み、明細金額 = 単価 × 数量
  pure def priceLine(deps: Dependencies, actor: Actor, line: UnvalidatedQuoteLine): Result[QuoteLine, QuotePriceError] =
    match line.productCode {
      | MalformedProductCode => Err(ValidationError)
      | ProductCodeText(code) => match toQuoteQuantity(line.quantity) {
        | Err(error) => Err(error)
        | Ok(quantity) => match findVisibleProduct(deps, actor, code) {
          | Err(error) => Err(error)
          | Ok(product) => Ok({
            productCode: product.code,
            name: product.name,
            quantity: quantity,
            lineTotal: product.unitPrice * quantity,
          })
        }
      }
    }

  /// 金額の percent %（0.01 単位に四捨五入）
  pure def percentOf(percent: int, amount: int): int = (amount * percent + 50) / 100

  /// ステップ3: 見積もりを作る。小計が1000以上なら、割引 = 小計の5%。合計 = 小計 − 割引
  pure def createQuote(lines: List[QuoteLine]): PriceQuote =
    val subtotal = lines.foldl(0, (sum, line) => sum + line.lineTotal)
    val discount = if (subtotal >= DISCOUNT_THRESHOLD) percentOf(DISCOUNT_PERCENT, subtotal) else 0
    { lines: lines, subtotal: subtotal, discount: discount, total: subtotal - discount }

  /// 見積もる（QuotePrice）: 明細の確認 → 明細ごとの価格 → 見積もりを作る。最初の失敗で終わる
  pure def quotePrice(deps: Dependencies, query: QuotePriceQuery): Result[PriceQuote, QuotePriceError] =
    match ensureNotEmpty(query.lines) {
      | Err(error) => Err(error)
      | Ok(lines) => match traverse(lines, line => priceLine(deps, query.actor, line)) {
        | Err(error) => Err(error)
        | Ok(quoteLines) => Ok(createQuote(quoteLines))
      }
    }

  // =====================================================================
  // 読むだけの状態（カタログ）。見積もりは何も保存しない
  // =====================================================================

  /// カタログに保存されている製品（「製品を登録する」が保存したもの）
  var products: CatalogProductCode -> Product

  // 検査のための記録（実装にはない）: 直前の実行（入力と結果）と、実行する前のカタログ
  type LastRun =
    | NotRunYet
    | Ran({ query: QuotePriceQuery, result: Result[PriceQuote, QuotePriceError] })
  var lastRun: LastRun
  var productsBefore: CatalogProductCode -> Product

  action init = all {
    products' = CATALOG,
    lastRun' = NotRunYet,
    productsBefore' = CATALOG,
  }

  /// 1回の見積もり。カタログを読むだけで、何も書き込まない。結果は呼び出した人に返す
  action runQuotePrice(query: QuotePriceQuery): bool = all {
    productsBefore' = products,
    products' = products,
    lastRun' = Ran({ query: query, result: quotePrice({ catalog: products }, query) }),
  }

  // =====================================================================
  // 検査で使う世界（カタログ、操作する人、入力の候補）
  // =====================================================================

  /// 検査で使うカタログ（実装の ProductStore の初期データと同じ。単価は 0.01 単位）
  pure val CATALOG: CatalogProductCode -> Product = Map(
    WidgetCode(1234) -> { code: WidgetCode(1234), name: "ウィジェット（小）", unitPrice: 1000, visibility: Published },
    WidgetCode(5678) -> { code: WidgetCode(5678), name: "ウィジェット（大）", unitPrice: 2500, visibility: Published },
    GizmoCode(123) -> { code: GizmoCode(123), name: "ギズモ", unitPrice: 350, visibility: Published },
    GizmoCode(999) -> { code: GizmoCode(999), name: "ギズモ（発売前）", unitPrice: 5000, visibility: Hidden },
  )

  pure val ACTORS: Set[Actor] = Set(Anonymous, Customer(1), CatalogAdmin(2))
  pure val PRODUCT_CODES: Set[UnvalidatedProductCode] = Set(
    ProductCodeText(WidgetCode(1234)),
    ProductCodeText(WidgetCode(5678)),
    ProductCodeText(GizmoCode(123)),
    ProductCodeText(GizmoCode(999)),
    ProductCodeText(WidgetCode(1)),
    MalformedProductCode,
  )
  pure val QUANTITIES: Set[int] = Set(0, 1, 2, 99, 100, 287, 10000, 10001)
  pure val LINES: Set[UnvalidatedQuoteLine] =
    tuples(PRODUCT_CODES, QUANTITIES).map(((code, quantity)) => { productCode: code, quantity: quantity })

  action step = {
    nondet actor = ACTORS.oneOf()
    nondet firstLine = LINES.oneOf()
    nondet secondLine = LINES.oneOf()
    nondet lineCount = Set(0, 1, 2).oneOf()
    val lines = [firstLine, secondLine].slice(0, lineCount)
    runQuotePrice({ actor: actor, lines: lines })
  }

  // =====================================================================
  // 守る性質（invariant）。返す結果のルールと「見積もってもカタログは変わらない」
  // =====================================================================

  /// リストのどの要素も条件を満たすか
  pure def allOf(items: List[a], condition: a => bool): bool =
    items.foldl(true, (ok, element) => ok and condition(element))

  /// 直前の実行が見積もりを返したなら、その入力と見積もりが条件を満たす（失敗やまだ実行していないときは true）
  def lastQuoteSatisfies(condition: (QuotePriceQuery, PriceQuote) => bool): bool =
    match lastRun {
      | Ran(execution) => match execution.result {
        | Ok(quote) => condition(execution.query, quote)
        | Err(_) => true
      }
      | NotRunYet => true
    }

  /// 直前の実行の結果が、これだったか
  def lastResultIs(expected: Result[PriceQuote, QuotePriceError]): bool =
    match lastRun {
      | Ran(execution) => execution.result == expected
      | NotRunYet => false
    }

  /// 直前の実行が見積もりを返し、その見積もりが条件を満たすか
  def quotedWith(condition: PriceQuote => bool): bool =
    match lastRun {
      | Ran(execution) => match execution.result {
        | Ok(quote) => condition(quote)
        | Err(_) => false
      }
      | NotRunYet => false
    }

  /// 直前の実行が「製品が見つからない」で終わり、その製品コードが条件を満たすか
  def notFoundWith(condition: CatalogProductCode => bool): bool =
    match lastRun {
      | Ran(execution) => match execution.result {
        | Err(error) => match error {
          | ProductNotFound(code) => condition(code)
          | ValidationError => false
        }
        | Ok(_) => false
      }
      | NotRunYet => false
    }

  /// 操作する人が見てよい製品だけのカタログ
  pure def visibleCatalog(actor: Actor, catalog: CatalogProductCode -> Product): CatalogProductCode -> Product =
    catalog.keys().filter(code => canView(actor, catalog.get(code).visibility)).mapBy(code => catalog.get(code))

  /// 見積もってもカタログは変わらない（クエリは何も保存しない）
  invariant queryChangesNothing = products == productsBefore

  /// 見積もりの明細は1つ以上で、入力の明細と同じ順番に、同じ製品コード・同じ数量で並ぶ
  invariant quoteFollowsQueryLines = lastQuoteSatisfies((query, quote) => and {
    quote.lines.length() > 0,
    quote.lines.length() == query.lines.length(),
    quote.lines.indices().forall(i => and {
      query.lines[i].productCode == ProductCodeText(quote.lines[i].productCode),
      query.lines[i].quantity == quote.lines[i].quantity,
    }),
  })

  /// 見積もりの数量は 1〜10000
  invariant quotedQuantitiesAreInRange = lastQuoteSatisfies((_, quote) =>
    allOf(quote.lines, line => MIN_QUANTITY <= line.quantity and line.quantity <= MAX_QUANTITY)
  )

  /// 見積もりに載る製品は、カタログにあり、操作する人が見てよいもの（公開中か、操作する人がカタログ管理者）
  invariant quotedProductsAreViewable = lastQuoteSatisfies((query, quote) =>
    allOf(quote.lines, line => and {
      products.keys().contains(line.productCode),
      match query.actor {
        | CatalogAdmin(_) => true
        | Customer(_) => products.get(line.productCode).visibility == Published
        | Anonymous => products.get(line.productCode).visibility == Published
      },
    })
  )

  /// 見てよくない製品は、ない製品と同じ答えになる（非公開の製品があることを漏らさない）
  invariant invisibleProductLooksMissing =
    match lastRun {
      | Ran(execution) =>
        execution.result == quotePrice({ catalog: visibleCatalog(execution.query.actor, products) }, execution.query)
      | NotRunYet => true
    }

  /// 明細の製品名と明細金額はカタログの製品から作る（明細金額 = 単価 × 数量）
  invariant lineTotalIsUnitPriceTimesQuantity = lastQuoteSatisfies((_, quote) =>
    allOf(quote.lines, line => and {
      products.keys().contains(line.productCode),
      line.name == products.get(line.productCode).name,
      line.lineTotal == products.get(line.productCode).unitPrice * line.quantity,
    })
  )

  /// 小計は明細金額の合計。割引は、小計が1000以上なら小計の5%（0.01 単位に四捨五入）、そうでなければ0
  invariant discountFollowsThreshold = lastQuoteSatisfies((_, quote) => and {
    quote.subtotal == quote.lines.foldl(0, (sum, line) => sum + line.lineTotal),
    quote.discount == (if (quote.subtotal >= DISCOUNT_THRESHOLD) percentOf(DISCOUNT_PERCENT, quote.subtotal) else 0),
  })

  /// 合計 = 小計 − 割引。割引は小計を超えないので、合計は 0 以上で小計以下
  invariant totalIsSubtotalMinusDiscount = lastQuoteSatisfies((_, quote) => and {
    quote.total == quote.subtotal - quote.discount,
    0 <= quote.discount,
    quote.discount <= quote.subtotal,
    0 <= quote.total,
  })

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation quotedWithDiscount = quotedWith(quote => quote.discount > 0)
  observation quotedWithoutDiscount = quotedWith(quote => quote.discount == 0)
  observation rejectedByValidation = lastResultIs(Err(ValidationError))
  /// カタログにない製品
  observation missingProductNotFound = notFoundWith(code => not(products.keys().contains(code)))
  /// カタログにあるが、操作する人が見てよくない製品
  observation hiddenProductNotFound = notFoundWith(code => products.keys().contains(code))

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  pure val SHOPPER: Actor = Customer(1)
  pure val ADMIN: Actor = CatalogAdmin(2)

  /// 小計が1000以上なら5%引き（10.00 × 100 = 1000.00 → 割引 50.00、合計 950.00）。カタログは変わらない
  run discountFromThresholdTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(WidgetCode(1234)), quantity: 100 }] }))
      .expect(and {
        lastResultIs(Ok({
          lines: [{ productCode: WidgetCode(1234), name: "ウィジェット（小）", quantity: 100, lineTotal: 100000 }],
          subtotal: 100000,
          discount: 5000,
          total: 95000,
        })),
        products == CATALOG,
      })

  /// 小計が1000未満なら割引はない（10.00 × 99 = 990.00）
  run noDiscountBelowThresholdTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(WidgetCode(1234)), quantity: 99 }] }))
      .expect(quotedWith(quote => quote.subtotal == 99000 and quote.discount == 0 and quote.total == 99000))

  /// 割引は 0.01 単位に四捨五入する（3.50 × 287 = 1004.50 → 5% は 50.225 → 50.23）
  run discountIsRoundedToCentsTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(GizmoCode(123)), quantity: 287 }] }))
      .expect(quotedWith(quote => quote.subtotal == 100450 and quote.discount == 5023 and quote.total == 95427))

  /// カタログ管理者は非公開の製品も見積もれる（50.00 × 2 = 100.00）
  run catalogAdminCanQuoteHiddenProductTest =
    init
      .then(runQuotePrice({ actor: ADMIN, lines: [{ productCode: ProductCodeText(GizmoCode(999)), quantity: 2 }] }))
      .expect(quotedWith(quote => quote.lines.length() == 1 and quote.total == 10000))

  /// 明細がなければ検証エラー
  run emptyLinesIsValidationErrorTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [] }))
      .expect(and { lastResultIs(Err(ValidationError)), products == CATALOG })

  /// 製品コードの形式が正しくなければ検証エラー
  run malformedProductCodeIsValidationErrorTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: MalformedProductCode, quantity: 1 }] }))
      .expect(lastResultIs(Err(ValidationError)))

  /// 数量が 1〜10000 の範囲外なら検証エラー
  run quantityOutOfRangeIsValidationErrorTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(WidgetCode(1234)), quantity: 10001 }] }))
      .expect(lastResultIs(Err(ValidationError)))

  /// カタログにない製品は見つからない
  run unknownProductIsNotFoundTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(WidgetCode(1)), quantity: 1 }] }))
      .expect(lastResultIs(Err(ProductNotFound(WidgetCode(1)))))

  /// 顧客には非公開の製品は「見つからない」（ない製品と同じ答え）。カタログは変わらない
  run hiddenProductIsNotFoundForCustomerTest =
    init
      .then(runQuotePrice({ actor: SHOPPER, lines: [{ productCode: ProductCodeText(GizmoCode(999)), quantity: 1 }] }))
      .expect(and { lastResultIs(Err(ProductNotFound(GizmoCode(999)))), products == CATALOG })
}
