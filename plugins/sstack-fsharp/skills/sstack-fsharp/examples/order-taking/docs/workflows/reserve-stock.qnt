// 在庫を引き当てる（ReserveStock）の形式仕様
//
// 流れの説明は reserve-stock.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck reserve-stock.qnt
//   quint test reserve-stock.qnt
//   quint run reserve-stock.qnt --max-steps=5 --max-samples=10000
//
// 仕様に書いたこと / 書かなかったこと:
// - 文字列の形式・文字数（注文 ID、在庫の製品コード）は Quint では書けない。制約付きの型（文書の data）が
//   受け持つので、ここでは「形式が正しいか」だけを区別する（MalformedOrderId、MalformedStockProductCode）。
// - 数量は整数で表す。ギズモの重さは 0.01kg 単位（place-order.qnt と同じ）。数量の範囲は製品の単位（ウィジェットは
//   個数、ギズモは kg）の数に当てるので、引き当てる数量の上限 1000000 は、ギズモでは 100000000（0.01kg 単位）になる。
// - 同じ OrderPlaced が2回届いても2回は引き当てないこと（処理済みのメッセージの記録）は、受け取る側の仕組みなので
//   event-flow.qnt に書いた。この仕様では、届いたコマンドを毎回1回の実行として扱う。
// - 前提: 在庫に記録のない製品は、在庫数0として読む（実装の availableOf に合わせた。文書には書いていない）。
module reserveStock {

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  /// 引き当ての対象の注文（OrderReference。注文コンテキストの注文 ID を、在庫の言葉で表したもの）
  type OrderReference = int

  /// 在庫の製品コード（StockProductCode）= W + 数字4桁 OR G + 数字3桁（中身は製品の番号）。
  /// 注文の製品コードとは別の型（意図的な重複）
  type StockProductCode = WidgetStockCode(int) | GizmoStockCode(int)

  /// 外から来た注文 ID。形式が正しければ注文 ID として読める
  type UnvalidatedOrderReference = OrderIdText(OrderReference) | MalformedOrderId

  /// 外から来た製品コード。形式が正しければ在庫の製品コードとして読める
  type UnvalidatedStockProductCode = StockProductCodeText(StockProductCode) | MalformedStockProductCode

  /// 外から来た明細（UnvalidatedReservationLine）
  type UnvalidatedReservationLine = { productCode: UnvalidatedStockProductCode, quantity: int }

  /// 引き当てのコマンド（ReserveStockCommand）= 注文 ID AND 明細のリスト
  type ReserveStockCommand = { orderId: UnvalidatedOrderReference, lines: List[UnvalidatedReservationLine] }

  /// 引き当ての明細（ReservationLine）= 在庫の製品コード AND 引き当てる数量（ReservationQuantity）
  type ReservationLine = { productCode: StockProductCode, quantity: int }

  /// 検証済みのコマンド（明細は1つ以上）
  type ValidatedCommand = { order: OrderReference, lines: List[ReservationLine] }

  /// 在庫数（StockLevel）= 在庫の製品コード AND 在庫の数量
  type StockLevel = { productCode: StockProductCode, quantity: int }

  /// 出力（成功）: 引き当てた（StockReserved）OR 在庫が足りなかった（StockReservationFailed）
  type ReserveStockEvent =
    | StockReserved({ order: OrderReference, lines: List[ReservationLine] })
    | StockReservationFailed({ order: OrderReference, shortProducts: List[StockProductCode] })

  /// 失敗: 検証エラー（ValidationError）。失敗はこれだけなので、和型ではなく、検証に失敗した項目の名前で表す
  type ValidationError = { fieldName: str }

  /// 成功したときに、まとめて保存するもの（SaveStockReservation の引数）。足りなかったときは、在庫数が空でイベントだけ
  type StockReservation = { stock: List[StockLevel], event: ReserveStockEvent }

  /// 引き当てる数量（ReservationQuantity）= 0 より大きく 1000000 以下（製品の単位）。0 は受け付けない。この仕様の整数では、ウィジェットは 1〜1000000 個、ギズモは 1〜100000000（0.01kg 単位）
  pure val MIN_RESERVATION_QUANTITY = 1

  /// 引き当てる数量の上限。製品の単位で 1000000（ウィジェットは個数、ギズモは kg。kg は 0.01kg 単位で表すので 100 倍）
  pure def maxReservationQuantity(productCode: StockProductCode): int =
    match productCode {
      | WidgetStockCode(_) => 1000000
      | GizmoStockCode(_) => 1000000 * 100
    }

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 製品ごとの今の在庫数（GetAvailableStock。在庫コンテキストの DB）
    availableStock: StockProductCode -> int,
  }

  // =====================================================================
  // ステップ（substep）。文書と同じ順番
  // =====================================================================

  pure def traverse(items: List[a], f: a => Result[b, e]): Result[List[b], e] =
    items.foldl(Ok([]), (acc, element) => match acc {
      | Err(error) => Err(error)
      | Ok(done) => match f(element) {
        | Ok(value) => Ok(done.append(value))
        | Err(error) => Err(error)
      }
    })

  /// 注文 ID の形式を検証する
  pure def toOrderReference(orderId: UnvalidatedOrderReference): Result[OrderReference, ValidationError] =
    match orderId {
      | OrderIdText(id) => Ok(id)
      | MalformedOrderId => Err({ fieldName: "OrderId" })
    }

  /// 明細ごとに、製品コードの形式と、引き当てる数量の範囲（0 より大きく 1000000 以下。製品の単位）を検証する
  pure def toReservationLine(line: UnvalidatedReservationLine): Result[ReservationLine, ValidationError] =
    match line.productCode {
      | MalformedStockProductCode => Err({ fieldName: "ProductCode" })
      | StockProductCodeText(code) =>
        if (MIN_RESERVATION_QUANTITY <= line.quantity and line.quantity <= maxReservationQuantity(code))
          Ok({ productCode: code, quantity: line.quantity })
        else Err({ fieldName: "Quantity" })
    }

  /// ステップ1: コマンドを検証する（注文 ID、明細が1つ以上あるか、明細ごとの製品コードと数量）。最初の検証エラーで終わる
  pure def validateCommand(command: ReserveStockCommand): Result[ValidatedCommand, ValidationError] =
    match toOrderReference(command.orderId) {
      | Err(error) => Err(error)
      | Ok(order) =>
        if (command.lines == []) Err({ fieldName: "Lines" })
        else match traverse(command.lines, toReservationLine) {
          | Err(error) => Err(error)
          | Ok(lines) => Ok({ order: order, lines: lines })
        }
    }

  /// 必要な数量のリストに、明細を1つ足す（同じ製品があれば、その数量に足す）
  pure def addRequired(required: List[StockLevel], line: ReservationLine): List[StockLevel] =
    if (required.select(need => need.productCode == line.productCode) == [])
      required.append({ productCode: line.productCode, quantity: line.quantity })
    else
      required.foldl([], (acc, need) => acc.append(
        if (need.productCode == line.productCode) { productCode: need.productCode, quantity: need.quantity + line.quantity }
        else need
      ))

  /// ステップ2: 製品ごとに、必要な数量を合計する（requiredByProduct）。製品は最初に出てきた順
  pure def requiredByProduct(lines: List[ReservationLine]): List[StockLevel] =
    lines.foldl([], (required, line) => addRequired(required, line))

  /// 製品の今の在庫数を読み込む（GetAvailableStock）。記録のない製品は0
  pure def getAvailableStock(deps: Dependencies, productCode: StockProductCode): int =
    if (deps.availableStock.keys().contains(productCode)) deps.availableStock.get(productCode) else 0

  /// ステップ3: 製品ごとに、今の在庫数を読み込む
  pure def readAvailableStock(deps: Dependencies, required: List[StockLevel]): List[StockLevel] =
    required.foldl([], (available, need) =>
      available.append({ productCode: need.productCode, quantity: getAvailableStock(deps, need.productCode) }))

  /// 在庫数のリストから、ある製品の数量を読む（なければ0）
  pure def quantityOf(levels: List[StockLevel], productCode: StockProductCode): int =
    levels.foldl(0, (found, level) => if (level.productCode == productCode) level.quantity else found)

  /// ステップ4: 判断する（decide）。足りない製品が1つもなければ、引き当て後の在庫数 = 今の在庫数 − 必要な数量。
  /// 1つでも足りなければ、1つも引き当てない（業務ルール: 一部だけの引き当てはしない）
  pure def decide(
    order: OrderReference,
    lines: List[ReservationLine],
    required: List[StockLevel],
    available: List[StockLevel],
  ): StockReservation =
    val shortProducts = required
      .select(need => quantityOf(available, need.productCode) < need.quantity)
      .foldl([], (codes, need) => codes.append(need.productCode))
    if (shortProducts == [])
      {
        stock: required.foldl([], (levels, need) => levels.append({
          productCode: need.productCode,
          quantity: quantityOf(available, need.productCode) - need.quantity,
        })),
        event: StockReserved({ order: order, lines: lines }),
      }
    else
      { stock: [], event: StockReservationFailed({ order: order, shortProducts: shortProducts }) }

  /// 在庫を引き当てる（ReserveStock）: 検証 → 合計 → 在庫数を読む → 判断。保存するものを返す
  pure def reserveStock(deps: Dependencies, command: ReserveStockCommand): Result[StockReservation, ValidationError] =
    match validateCommand(command) {
      | Err(error) => Err(error)
      | Ok(validated) =>
        val required = requiredByProduct(validated.lines)
        Ok(decide(validated.order, validated.lines, required, readAvailableStock(deps, required)))
    }

  /// ステップ5で在庫数を書き込む（SaveStockReservation）。足りなかったときは levels が空なので、在庫数は変わらない
  pure def saveStockLevels(stock: StockProductCode -> int, levels: List[StockLevel]): StockProductCode -> int =
    levels.foldl(stock, (saved, level) => saved.put(level.productCode, level.quantity))

  // =====================================================================
  // 保存される状態（SaveStockReservation が、在庫数とイベントをまとめて書き込む）
  // =====================================================================

  /// 製品ごとの在庫数
  var stock: StockProductCode -> int
  /// アウトボックス（他のコンテキストに知らせるイベント）
  var outbox: List[ReserveStockEvent]

  // 検査のための記録（実装にはない）: 直前の実行の結果とコマンド、実行する前の状態
  type LastRun =
    | NotRunYet
    | Reserved(ReserveStockCommand)
    | ReservationFailed(ReserveStockCommand)
    | Rejected({ command: ReserveStockCommand, error: ValidationError })
  var lastRun: LastRun
  var stockBefore: StockProductCode -> int
  var outboxBefore: List[ReserveStockEvent]

  pure val INITIAL_STOCK: StockProductCode -> int =
    Map(WidgetStockCode(1) -> 10, WidgetStockCode(2) -> 5, GizmoStockCode(1) -> 100)

  action init = all {
    stock' = INITIAL_STOCK,
    outbox' = [],
    lastRun' = NotRunYet,
    stockBefore' = INITIAL_STOCK,
    outboxBefore' = [],
  }

  /// 1回の実行。読み込みから保存までが1つのトランザクション（在庫数は、同じ遷移の今の在庫から読む）。
  /// 成功なら引き当て後の在庫数とイベントをまとめて保存する（SaveStockReservation）。検証エラーなら何も保存しない
  action runReserveStock(command: ReserveStockCommand): bool = all {
    stockBefore' = stock,
    outboxBefore' = outbox,
    match reserveStock({ availableStock: stock }, command) {
      | Ok(saved) => all {
        stock' = saveStockLevels(stock, saved.stock),
        outbox' = outbox.append(saved.event),
        lastRun' = match saved.event {
          | StockReserved(_) => Reserved(command)
          | StockReservationFailed(_) => ReservationFailed(command)
        },
      }
      | Err(error) => all {
        stock' = stock,
        outbox' = outbox,
        lastRun' = Rejected({ command: command, error: error }),
      }
    },
  }

  // =====================================================================
  // 検査で使う世界（入力の候補）
  // =====================================================================

  pure val ORDER_IDS: Set[UnvalidatedOrderReference] = Set(OrderIdText(1), OrderIdText(2), MalformedOrderId)
  pure val PRODUCT_CODES: Set[UnvalidatedStockProductCode] = Set(
    StockProductCodeText(WidgetStockCode(1)),
    StockProductCodeText(WidgetStockCode(2)),
    StockProductCodeText(WidgetStockCode(3)),
    StockProductCodeText(GizmoStockCode(1)),
    MalformedStockProductCode,
  )
  /// 数量の候補（1000000 と 100000000 の前後は、ウィジェットとギズモの上限の境目）
  pure val QUANTITIES: Set[int] = Set(-1, 0, 1, 4, 6, 1000000, 1000001, 100000000, 100000001)
  pure val LINES: Set[UnvalidatedReservationLine] =
    tuples(PRODUCT_CODES, QUANTITIES).map(((code, quantity)) => { productCode: code, quantity: quantity })

  action step = {
    nondet orderId = ORDER_IDS.oneOf()
    nondet firstLine = LINES.oneOf()
    nondet secondLine = LINES.oneOf()
    nondet thirdLine = LINES.oneOf()
    nondet lineCount = Set(0, 1, 2, 3).oneOf()
    runReserveStock({ orderId: orderId, lines: [firstLine, secondLine, thirdLine].slice(0, lineCount) })
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  /// 在庫数を読む（記録のない製品は0）
  pure def stockOf(levels: StockProductCode -> int, productCode: StockProductCode): int =
    if (levels.keys().contains(productCode)) levels.get(productCode) else 0

  /// コマンドの明細のうち、ある製品の数量の合計
  pure def orderedTotal(command: ReserveStockCommand, productCode: StockProductCode): int =
    command.lines.foldl(0, (total, line) =>
      if (line.productCode == StockProductCodeText(productCode)) total + line.quantity else total)

  /// コマンドの明細に出てくる製品
  pure def orderedProducts(command: ReserveStockCommand): Set[StockProductCode] =
    command.lines.foldl(Set(), (codes, line) => match line.productCode {
      | StockProductCodeText(code) => codes.union(Set(code))
      | MalformedStockProductCode => codes
    })

  /// 明細の合計が、実行する前の在庫数より多い製品
  pure def shortProductsOf(command: ReserveStockCommand, before: StockProductCode -> int): Set[StockProductCode] =
    orderedProducts(command).filter(code => orderedTotal(command, code) > stockOf(before, code))

  pure def orderIdOf(command: ReserveStockCommand): OrderReference =
    match command.orderId {
      | OrderIdText(id) => id
      | MalformedOrderId => -1
    }

  pure def linesTotal(lines: List[ReservationLine], productCode: StockProductCode): int =
    lines.foldl(0, (total, line) => if (line.productCode == productCode) total + line.quantity else total)

  /// 直前の実行で、アウトボックスに1つだけイベントが増え、それが条件を満たす
  def addedOneEvent(isExpected: ReserveStockEvent => bool): bool =
    if (outbox.length() == outboxBefore.length() + 1) isExpected(outbox[outbox.length() - 1]) else false

  /// どの明細の数量も、引き当てる数量の範囲（0 より大きく 1000000 以下。製品の単位）に入っている
  pure def allQuantitiesInRange(command: ReserveStockCommand): bool =
    command.lines.foldl(true, (ok, line) => ok and match line.productCode {
      | StockProductCodeText(code) => MIN_RESERVATION_QUANTITY <= line.quantity and line.quantity <= maxReservationQuantity(code)
      | MalformedStockProductCode => false
    })

  /// 在庫数は負にならない
  invariant stockNeverNegative = stock.keys().forall(code => stock.get(code) >= 0)

  /// 引き当てたら、製品ごとに、明細の数量の合計をちょうど在庫から引く（ほかの製品の在庫は変えない）
  invariant reservationTakesSummedQuantities =
    match lastRun {
      | Reserved(command) =>
        stock.keys().union(stockBefore.keys()).forall(code =>
          stockOf(stock, code) == stockOf(stockBefore, code) - orderedTotal(command, code))
      | _ => true
    }

  /// 在庫が足りなかったら、どの製品の在庫も変えない（一部だけの引き当てはしない）
  invariant noPartialReservation =
    match lastRun {
      | ReservationFailed(_) => stock == stockBefore
      | _ => true
    }

  /// StockReservationFailed が挙げる製品は、明細の数量の合計が在庫数より多い製品ちょうど（1つ以上）
  invariant failureListsExactlyTheShortProducts =
    match lastRun {
      | ReservationFailed(command) =>
        val expected = shortProductsOf(command, stockBefore)
        expected != Set() and addedOneEvent(event => match event {
          | StockReservationFailed(failed) => failed.shortProducts.foldl(Set(), (codes, code) => codes.union(Set(code))) == expected
          | StockReserved(_) => false
        })
      | _ => true
    }

  /// 引き当てた・足りなかったになるのは、明細が1つ以上あり、どの明細の数量も 0 より大きく 1000000 以下（製品の単位）のコマンドだけ
  invariant onlyCommandsWithValidLinesAreDecided =
    match lastRun {
      | Reserved(command) => command.lines != [] and allQuantitiesInRange(command)
      | ReservationFailed(command) => command.lines != [] and allQuantitiesInRange(command)
      | _ => true
    }

  /// 検証エラーなら、在庫数もイベントも保存しない
  invariant failureSavesNothing =
    match lastRun {
      | Rejected(_) => stock == stockBefore and outbox == outboxBefore
      | _ => true
    }

  /// 実行ごとに、その注文のイベントを1つだけ出す（引き当てたら、コマンドと同じ明細の StockReserved。足りなかったら StockReservationFailed）
  invariant eachRunAnnouncesItsResult =
    match lastRun {
      | Reserved(command) => addedOneEvent(event => match event {
        | StockReserved(reserved) => and {
          reserved.order == orderIdOf(command),
          reserved.lines.length() == command.lines.length(),
          orderedProducts(command).forall(code => linesTotal(reserved.lines, code) == orderedTotal(command, code)),
        }
        | StockReservationFailed(_) => false
      })
      | ReservationFailed(command) => addedOneEvent(event => match event {
        | StockReservationFailed(failed) => failed.order == orderIdOf(command)
        | StockReserved(_) => false
      })
      | Rejected(_) => true
      | NotRunYet => true
    }

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation reserved = match lastRun {
    | Reserved(_) => true
    | _ => false
  }
  observation reservationFailed = match lastRun {
    | ReservationFailed(_) => true
    | _ => false
  }
  observation rejectedByValidation = match lastRun {
    | Rejected(_) => true
    | _ => false
  }
  observation rejectedEmptyCommand = match lastRun {
    | Rejected(rejected) => rejected.command.lines == [] and rejected.error == { fieldName: "Lines" }
    | _ => false
  }
  observation rejectedZeroQuantity = match lastRun {
    | Rejected(rejected) =>
      rejected.error == { fieldName: "Quantity" } and rejected.command.lines.foldl(false, (found, line) => found or line.quantity == 0)
    | _ => false
  }
  /// ギズモは kg で上限を見るので、ウィジェットの上限（1000000）を超える数（0.01kg 単位）でも検証を通る
  observation largeGizmoWeightPassesValidation = match lastRun {
    | Reserved(_) => false
    | ReservationFailed(command) => command.lines.foldl(false, (found, line) =>
      found or (line.productCode == StockProductCodeText(GizmoStockCode(1)) and line.quantity > 1000000))
    | _ => false
  }
  /// 明細ごとには足りるが、同じ製品の数量を合計すると足りない
  observation shortOnlyAfterSumming = match lastRun {
    | ReservationFailed(command) => command.lines.foldl(true, (fits, line) => fits and match line.productCode {
      | StockProductCodeText(code) => line.quantity <= stockOf(stockBefore, code)
      | MalformedStockProductCode => true
    })
    | _ => false
  }

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  pure def line(code: StockProductCode, quantity: int): UnvalidatedReservationLine =
    { productCode: StockProductCodeText(code), quantity: quantity }

  /// 直前の実行が、その項目の検証エラーで終わった
  def rejectedBecauseOf(fieldName: str): bool =
    match lastRun {
      | Rejected(rejected) => rejected.error == { fieldName: fieldName }
      | _ => false
    }

  /// 在庫が足りれば引き当て、引き当て後の在庫数と StockReserved を保存する
  run enoughStockIsReservedTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [line(WidgetStockCode(1), 4)] }))
      .expect(and {
        lastRun == Reserved({ orderId: OrderIdText(1), lines: [line(WidgetStockCode(1), 4)] }),
        stock.get(WidgetStockCode(1)) == 6,
        stock.get(GizmoStockCode(1)) == 100,
        outbox == [StockReserved({ order: 1, lines: [{ productCode: WidgetStockCode(1), quantity: 4 }] })],
      })

  /// 同じ製品の数量は合計して判定し、足りなければ1つも引き当てず、StockReservationFailed だけを保存する
  run summedShortageReservesNothingTest =
    init
      .then(runReserveStock({
        orderId: OrderIdText(1),
        lines: [line(WidgetStockCode(1), 6), line(WidgetStockCode(1), 6), line(GizmoStockCode(1), 1)],
      }))
      .expect(and {
        stock == INITIAL_STOCK,
        outbox == [StockReservationFailed({ order: 1, shortProducts: [WidgetStockCode(1)] })],
      })

  /// 在庫に記録のない製品は在庫数0として読むので、足りなかったになる
  run unrecordedProductIsShortTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [line(WidgetStockCode(3), 1)] }))
      .expect(and {
        stock == INITIAL_STOCK,
        outbox == [StockReservationFailed({ order: 1, shortProducts: [WidgetStockCode(3)] })],
      })

  /// 製品コードの形式が正しくなければ検証エラーで、何も保存しない
  run malformedProductCodeSavesNothingTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [{ productCode: MalformedStockProductCode, quantity: 1 }] }))
      .expect(and { rejectedBecauseOf("ProductCode"), stock == INITIAL_STOCK, outbox == [] })

  /// 明細が1つもなければ検証エラーで、何も保存しない（引き当てるものがない）
  run emptyCommandSavesNothingTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [] }))
      .expect(and { rejectedBecauseOf("Lines"), stock == INITIAL_STOCK, outbox == [] })

  /// 数量が0の明細があれば検証エラーで、ほかの明細も引き当てない
  run zeroQuantityLineSavesNothingTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [line(WidgetStockCode(1), 4), line(GizmoStockCode(1), 0)] }))
      .expect(and { rejectedBecauseOf("Quantity"), stock == INITIAL_STOCK, outbox == [] })

  /// 数量が範囲外（1000000 個を超える）なら検証エラーで、何も保存しない
  run quantityOverLimitSavesNothingTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [line(WidgetStockCode(1), 1000001)] }))
      .expect(and { rejectedBecauseOf("Quantity"), stock == INITIAL_STOCK, outbox == [] })

  /// ギズモの上限は kg で 1000000（0.01kg 単位で 100000000）。それを超えなければ検証は通り、在庫と比べて判断する
  run gizmoLimitIsInKilogramsTest =
    init
      .then(runReserveStock({ orderId: OrderIdText(1), lines: [line(GizmoStockCode(1), 100000000)] }))
      .expect(outbox == [StockReservationFailed({ order: 1, shortProducts: [GizmoStockCode(1)] })])
      .then(runReserveStock({ orderId: OrderIdText(2), lines: [line(GizmoStockCode(1), 100000001)] }))
      .expect(rejectedBecauseOf("Quantity"))

  /// 注文 ID の形式が正しくなければ検証エラー
  run malformedOrderIdIsValidationErrorTest =
    init
      .then(runReserveStock({ orderId: MalformedOrderId, lines: [line(WidgetStockCode(1), 1)] }))
      .expect(and { rejectedBecauseOf("OrderId"), stock == INITIAL_STOCK, outbox == [] })
}
