// 注文を受け付ける（PlaceOrder）の形式仕様
//
// 流れの説明は place-order.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck place-order.qnt
//   quint test place-order.qnt
//   quint run place-order.qnt --max-steps=5 --max-samples=3000
//
// 仕様に書いたこと / 書かなかったこと:
// - 文字列の形式・文字数（メールアドレス、郵便番号など）は Quint では書けない。制約付きの型（文書の data）が
//   受け持つので、ここでは「形式が正しいか」だけを区別する（FieldInput、MalformedAddress など）。
// - 金額は 0.01 単位、ギズモの重さは 0.01kg 単位の整数で表す（価格の上限 1000 → 100000、0.05kg → 5）。
// - 前提: 注文 ID は呼び出し側が注文ごとに新しく作る。同じ注文 ID が2回来たときの扱いは、このお手本では決めていない
//   （step の「まだ保存されていない注文 ID」という条件）。
module placeOrder {

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  /// 外から来たままの値。形式の規則は制約付きの型が持つので、正しいかどうかだけを表す
  type FieldInput = WellFormed | Malformed

  type OrderId = int

  /// 住所。住所確認サービスで調べるときの番号で表す
  type AddressId = int

  /// 製品コード（ProductCode）= ウィジェットのコード OR ギズモのコード（中身は製品の番号）
  type ProductCode = WidgetCode(int) | GizmoCode(int)

  /// 外から来た製品コード。形式が正しければ製品コードとして読める
  type UnvalidatedProductCode = ProductCodeText(ProductCode) | MalformedProductCode

  /// 外から来た住所
  type UnvalidatedAddress = AddressText(AddressId) | MalformedAddress

  /// 明細（数量は、ウィジェットなら個数、ギズモなら 0.01kg 単位の重さ）
  type UnvalidatedOrderLine = { productCode: UnvalidatedProductCode, quantity: int }

  /// 未検証の注文（UnvalidatedOrder）
  type UnvalidatedOrder = {
    orderId: OrderId,
    customerInfo: FieldInput,
    shippingAddress: UnvalidatedAddress,
    billingAddress: UnvalidatedAddress,
    lines: List[UnvalidatedOrderLine],
  }

  /// 注文の数量（OrderQuantity）= 個数（Units）OR 重さ（Kilograms。0.01kg 単位）
  type OrderQuantity = Units(int) | Kilograms(int)

  type ValidatedOrderLine = { productCode: ProductCode, quantity: OrderQuantity }

  /// 検証済みの注文（ValidatedOrder）。明細は1つ以上
  type ValidatedOrder = { orderId: OrderId, billingAddress: AddressId, lines: List[ValidatedOrderLine] }

  type PricedOrderLine = { productCode: ProductCode, quantity: OrderQuantity, linePrice: int }

  /// 価格計算済みの注文（PricedOrder）。保存するときは引き当て待ち（PendingStock）になる
  type PricedOrder = {
    orderId: OrderId,
    billingAddress: AddressId,
    amountToBill: int,
    lines: List[PricedOrderLine],
  }

  type PlaceOrderEvent =
    | OrderPlaced(PricedOrder)
    | BillableOrderPlaced({ orderId: OrderId, billingAddress: AddressId, amountToBill: int })

  /// 失敗: 検証エラー（ValidationError）OR 価格計算エラー（PricingError）
  type PlaceOrderError = ValidationError | PricingError

  /// 成功したときに、まとめて保存するもの（SavePlacedOrder の引数）
  type PlacedOrder = { order: PricedOrder, events: List[PlaceOrderEvent] }

  pure val MIN_UNITS = 1
  pure val MAX_UNITS = 1000
  pure val MIN_KILOGRAMS = 5
  pure val MAX_KILOGRAMS = 10000
  pure val MAX_PRICE = 100000
  pure val MAX_BILLING_AMOUNT = 1000000

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 製品コードがあるか（CheckProductCodeExists。カタログの「注文できる製品」）
    orderableProducts: Set[ProductCode],
    // 住所が実在するか（CheckAddressExists。住所確認サービス）
    existingAddresses: Set[AddressId],
    // 製品の価格（GetProductPrice。カタログ。0.01 単位）
    productPrices: ProductCode -> int,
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

  pure def isValidAddress(deps: Dependencies, address: UnvalidatedAddress): bool =
    match address {
      | AddressText(id) => deps.existingAddresses.contains(id)
      | MalformedAddress => false
    }

  pure def addressIdOf(address: UnvalidatedAddress): AddressId =
    match address {
      | AddressText(id) => id
      | MalformedAddress => -1
    }

  /// 製品の種類に合わせて数量を検証する（ウィジェットは個数、ギズモは重さ）
  pure def toOrderQuantity(code: ProductCode, quantity: int): Result[OrderQuantity, PlaceOrderError] =
    match code {
      | WidgetCode(_) =>
        if (MIN_UNITS <= quantity and quantity <= MAX_UNITS) Ok(Units(quantity)) else Err(ValidationError)
      | GizmoCode(_) =>
        if (MIN_KILOGRAMS <= quantity and quantity <= MAX_KILOGRAMS) Ok(Kilograms(quantity)) else Err(ValidationError)
    }

  /// 製品コードの形式を検証し、注文できる製品かを確かめ、数量を検証する
  pure def toValidatedOrderLine(deps: Dependencies, line: UnvalidatedOrderLine): Result[ValidatedOrderLine, PlaceOrderError] =
    match line.productCode {
      | MalformedProductCode => Err(ValidationError)
      | ProductCodeText(code) =>
        if (not(deps.orderableProducts.contains(code))) Err(ValidationError)
        else match toOrderQuantity(code, line.quantity) {
          | Ok(quantity) => Ok({ productCode: code, quantity: quantity })
          | Err(error) => Err(error)
        }
    }

  /// 注文を検証する（ValidateOrder）。最初の検証エラーで終わる
  pure def validateOrder(deps: Dependencies, order: UnvalidatedOrder): Result[ValidatedOrder, PlaceOrderError] =
    if (order.customerInfo == Malformed) Err(ValidationError)
    else if (not(isValidAddress(deps, order.shippingAddress))) Err(ValidationError)
    else if (not(isValidAddress(deps, order.billingAddress))) Err(ValidationError)
    // 明細が1つもない注文は受け付けない（在庫の引き当てが検証エラーになり、引き当て待ちのまま残るため）
    else if (order.lines == []) Err(ValidationError)
    else match traverse(order.lines, line => toValidatedOrderLine(deps, line)) {
      | Ok(lines) => Ok({ orderId: order.orderId, billingAddress: addressIdOf(order.billingAddress), lines: lines })
      | Err(error) => Err(error)
    }

  /// 明細金額 = 単価 × 数量（ギズモは 0.01kg 単位なので 100 で割る。仕様の価格は 1 単位刻みなので割り切れる）
  pure def linePriceOf(deps: Dependencies, line: ValidatedOrderLine): int =
    val unitPrice = deps.productPrices.get(line.productCode)
    match line.quantity {
      | Units(count) => unitPrice * count
      | Kilograms(weight) => unitPrice * weight / 100
    }

  pure def priceOrderLine(deps: Dependencies, line: ValidatedOrderLine): Result[PricedOrderLine, PlaceOrderError] =
    val linePrice = linePriceOf(deps, line)
    if (linePrice <= MAX_PRICE) Ok({ productCode: line.productCode, quantity: line.quantity, linePrice: linePrice })
    else Err(PricingError)

  pure def sumLinePrices(lines: List[PricedOrderLine]): int =
    lines.foldl(0, (total, line) => total + line.linePrice)

  /// 価格を計算する（PriceOrder）。明細金額か請求額が上限を超えたら価格計算エラー
  pure def priceOrder(deps: Dependencies, order: ValidatedOrder): Result[PricedOrder, PlaceOrderError] =
    match traverse(order.lines, line => priceOrderLine(deps, line)) {
      | Err(error) => Err(error)
      | Ok(lines) =>
        val amountToBill = sumLinePrices(lines)
        if (amountToBill <= MAX_BILLING_AMOUNT)
          Ok({ orderId: order.orderId, billingAddress: order.billingAddress, amountToBill: amountToBill, lines: lines })
        else Err(PricingError)
    }

  /// イベントを作る（CreateEvents）。請求額が0より大きいときだけ BillableOrderPlaced も作る
  pure def createEvents(order: PricedOrder): List[PlaceOrderEvent] =
    val placed = [OrderPlaced(order)]
    if (order.amountToBill > 0)
      placed.append(BillableOrderPlaced({
        orderId: order.orderId,
        billingAddress: order.billingAddress,
        amountToBill: order.amountToBill,
      }))
    else placed

  /// 注文を受け付ける（PlaceOrder）: 検証 → 価格計算 → イベントを作る。保存するものを返す
  pure def placeOrder(deps: Dependencies, input: UnvalidatedOrder): Result[PlacedOrder, PlaceOrderError] =
    match validateOrder(deps, input) {
      | Err(error) => Err(error)
      | Ok(validated) => match priceOrder(deps, validated) {
        | Err(error) => Err(error)
        | Ok(priced) => Ok({ order: priced, events: createEvents(priced) })
      }
    }

  // =====================================================================
  // 保存される状態（SavePlacedOrder が、注文とイベントをまとめて書き込む）
  // =====================================================================

  /// 引き当て待ち（PendingStock）の注文
  var pendingOrders: OrderId -> PricedOrder
  /// アウトボックス（他のコンテキストに知らせるイベント）
  var outbox: List[PlaceOrderEvent]

  // 検査のための記録（実装にはない）: 直前の実行の結果と、実行する前の状態
  type LastRun = NotRunYet | Placed(OrderId) | Rejected(PlaceOrderError)
  var lastRun: LastRun
  var pendingOrdersBefore: OrderId -> PricedOrder
  var outboxBefore: List[PlaceOrderEvent]

  action init = all {
    pendingOrders' = Map(),
    outbox' = [],
    lastRun' = NotRunYet,
    pendingOrdersBefore' = Map(),
    outboxBefore' = [],
  }

  /// 1回の実行。成功なら注文とイベントをまとめて保存する（SavePlacedOrder）。失敗なら何も保存しない
  action runPlaceOrder(deps: Dependencies, input: UnvalidatedOrder): bool = all {
    pendingOrdersBefore' = pendingOrders,
    outboxBefore' = outbox,
    match placeOrder(deps, input) {
      | Ok(placed) => all {
        pendingOrders' = pendingOrders.put(placed.order.orderId, placed.order),
        outbox' = outbox.concat(placed.events),
        lastRun' = Placed(placed.order.orderId),
      }
      | Err(error) => all {
        pendingOrders' = pendingOrders,
        outbox' = outbox,
        lastRun' = Rejected(error),
      }
    },
  }

  // =====================================================================
  // 検査で使う世界（カタログ、住所、入力の候補）
  // =====================================================================

  pure val DEPS: Dependencies = {
    orderableProducts: Set(WidgetCode(1), WidgetCode(3), GizmoCode(1)),
    existingAddresses: Set(1),
    productPrices: Map(WidgetCode(1) -> 40000, WidgetCode(3) -> 0, GizmoCode(1) -> 1000),
  }

  pure val PRODUCT_CODES: Set[UnvalidatedProductCode] = Set(
    ProductCodeText(WidgetCode(1)),
    ProductCodeText(WidgetCode(2)),
    ProductCodeText(WidgetCode(3)),
    ProductCodeText(GizmoCode(1)),
    MalformedProductCode,
  )
  pure val QUANTITIES: Set[int] = Set(0, 1, 2, 3, 4, 5, 10000, 10001)
  pure val LINES: Set[UnvalidatedOrderLine] =
    tuples(PRODUCT_CODES, QUANTITIES).map(((code, quantity)) => { productCode: code, quantity: quantity })
  pure val ADDRESSES: Set[UnvalidatedAddress] = Set(AddressText(1), AddressText(2), MalformedAddress)

  action step = {
    nondet orderId = 1.to(6).oneOf()
    nondet customerInfo = Set(WellFormed, Malformed).oneOf()
    nondet shippingAddress = ADDRESSES.oneOf()
    nondet billingAddress = ADDRESSES.oneOf()
    nondet firstLine = LINES.oneOf()
    nondet otherLine = LINES.oneOf()
    nondet lineCount = Set(0, 1, 2, 11).oneOf()
    val lines = range(0, lineCount).foldl([], (acc, i) => acc.append(if (i == 0) firstLine else otherLine))
    all {
      // 前提: 注文 ID は注文ごとに新しい
      not(pendingOrders.keys().contains(orderId)),
      runPlaceOrder(DEPS, {
        orderId: orderId,
        customerInfo: customerInfo,
        shippingAddress: shippingAddress,
        billingAddress: billingAddress,
        lines: lines,
      }),
    }
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  pure def countOrderPlaced(events: List[PlaceOrderEvent], id: OrderId): int =
    events.select(event => match event {
      | OrderPlaced(order) => order.orderId == id
      | BillableOrderPlaced(_) => false
    }).length()

  pure def countBillableOrderPlaced(events: List[PlaceOrderEvent], id: OrderId): int =
    events.select(event => match event {
      | OrderPlaced(_) => false
      | BillableOrderPlaced(billable) => billable.orderId == id
    }).length()

  pure def eventOrderId(event: PlaceOrderEvent): OrderId =
    match event {
      | OrderPlaced(order) => order.orderId
      | BillableOrderPlaced(billable) => billable.orderId
    }

  /// 検証エラー・価格計算エラーなら、注文もイベントも保存しない
  invariant failureSavesNothing =
    match lastRun {
      | Rejected(_) => pendingOrders == pendingOrdersBefore and outbox == outboxBefore
      | Placed(_) => true
      | NotRunYet => true
    }

  /// 保存した注文には、明細が1つ以上ある
  invariant savedOrdersHaveLines = pendingOrders.keys().forall(id => pendingOrders.get(id).lines != [])

  /// 保存した注文の請求額は明細金額の合計で、明細金額も請求額も上限を超えない
  invariant savedOrdersArePriced =
    pendingOrders.keys().forall(id =>
      val order = pendingOrders.get(id)
      and {
        order.amountToBill == sumLinePrices(order.lines),
        order.amountToBill <= MAX_BILLING_AMOUNT,
        order.lines.foldl(true, (ok, line) => ok and line.linePrice <= MAX_PRICE),
      }
    )

  /// 保存した注文の数量は製品の種類に合っている（ウィジェットは個数、ギズモは重さ）
  invariant quantitiesMatchProductKind =
    pendingOrders.keys().forall(id =>
      pendingOrders.get(id).lines.foldl(true, (ok, line) => ok and match line.productCode {
        | WidgetCode(_) => match line.quantity {
          | Units(count) => MIN_UNITS <= count and count <= MAX_UNITS
          | Kilograms(_) => false
        }
        | GizmoCode(_) => match line.quantity {
          | Units(_) => false
          | Kilograms(weight) => MIN_KILOGRAMS <= weight and weight <= MAX_KILOGRAMS
        }
      })
    )

  /// 保存した注文ごとに OrderPlaced が1つ。BillableOrderPlaced は請求額が0より大きいときだけ1つ
  invariant everySavedOrderIsAnnounced =
    pendingOrders.keys().forall(id => and {
      countOrderPlaced(outbox, id) == 1,
      countBillableOrderPlaced(outbox, id) == (if (pendingOrders.get(id).amountToBill > 0) 1 else 0),
    })

  /// 保存していない注文のイベントは出さない
  invariant noEventWithoutSavedOrder =
    outbox.foldl(true, (ok, event) => ok and pendingOrders.keys().contains(eventOrderId(event)))

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation placedWithBill = match lastRun {
    | Placed(id) => pendingOrders.get(id).amountToBill > 0
    | _ => false
  }
  observation placedWithoutBill = match lastRun {
    | Placed(id) => pendingOrders.get(id).amountToBill == 0
    | _ => false
  }
  observation rejectedByValidation = lastRun == Rejected(ValidationError)
  observation rejectedByPricing = lastRun == Rejected(PricingError)

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  pure val WIDGET_LINE: UnvalidatedOrderLine = { productCode: ProductCodeText(WidgetCode(1)), quantity: 2 }
  pure val VALID_ORDER: UnvalidatedOrder = {
    orderId: 1,
    customerInfo: WellFormed,
    shippingAddress: AddressText(1),
    billingAddress: AddressText(1),
    lines: [WIDGET_LINE],
  }

  /// 正しい注文は引き当て待ちとして保存され、OrderPlaced と BillableOrderPlaced を出す
  run validOrderIsPlacedTest =
    init
      .then(runPlaceOrder(DEPS, VALID_ORDER))
      .expect(and {
        lastRun == Placed(1),
        pendingOrders.get(1).amountToBill == 80000,
        outbox.length() == 2,
        countBillableOrderPlaced(outbox, 1) == 1,
      })

  /// 存在しない製品なら検証エラーで、何も保存しない
  run unknownProductSavesNothingTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: [{ productCode: ProductCodeText(WidgetCode(2)), quantity: 1 }] }))
      .expect(and { lastRun == Rejected(ValidationError), pendingOrders == Map(), outbox == [] })

  /// 住所が実在しなければ検証エラー
  run unknownAddressIsValidationErrorTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, shippingAddress: AddressText(2) }))
      .expect(lastRun == Rejected(ValidationError))

  /// 明細が1つもない注文は検証エラーで、何も保存しない
  run orderWithoutLinesSavesNothingTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: [] }))
      .expect(and { lastRun == Rejected(ValidationError), pendingOrders == Map(), outbox == [] })

  /// ギズモの数量が重さの範囲外（0.05kg 未満）なら検証エラー
  run gizmoUnderMinimumWeightIsValidationErrorTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: [{ productCode: ProductCodeText(GizmoCode(1)), quantity: 4 }] }))
      .expect(lastRun == Rejected(ValidationError))

  /// 明細金額が上限を超えたら価格計算エラーで、何も保存しない
  run linePriceOverLimitIsPricingErrorTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: [{ ...WIDGET_LINE, quantity: 3 }] }))
      .expect(and { lastRun == Rejected(PricingError), pendingOrders == Map(), outbox == [] })

  /// 請求額が上限を超えたら価格計算エラー
  run billingAmountOverLimitIsPricingErrorTest =
    val heavyGizmo = { productCode: ProductCodeText(GizmoCode(1)), quantity: 10000 }
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: range(0, 11).foldl([], (acc, _) => acc.append(heavyGizmo)) }))
      .expect(lastRun == Rejected(PricingError))

  /// 請求額が0なら BillableOrderPlaced は出さない
  run zeroAmountOrderHasNoBillableEventTest =
    init
      .then(runPlaceOrder(DEPS, { ...VALID_ORDER, lines: [{ productCode: ProductCodeText(WidgetCode(3)), quantity: 1 }] }))
      .expect(and { lastRun == Placed(1), outbox.length() == 1, countBillableOrderPlaced(outbox, 1) == 0 })
}
