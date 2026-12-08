// 在庫の引き当て結果を反映する（ApplyStockReservation）の形式仕様
//
// 流れの説明は apply-stock-reservation.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck apply-stock-reservation.qnt
//   quint test apply-stock-reservation.qnt
//   quint run apply-stock-reservation.qnt --max-steps=5 --max-samples=3000
//
// 仕様に書いたこと / 書かなかったこと:
// - 価格計算済みの注文（PricedOrder）と製品コード（ProductCode）は place-order.qnt の型を使う（実装でも、注文の
//   ライフサイクルの型を PlaceOrder と共有している）。quint test は place-order.qnt のシナリオも一緒に流す。
// - 同じ結果が2回届いたときに捨てること（処理済みのメッセージの記録）は、受け取る側の仕組みなので event-flow.qnt に
//   書いた。この仕様では、2回目が届いたら OrderAlreadyResolved で終わり、何も保存しないことだけを書く。
// - 前提: 足りなかった製品のリストは、届いたものをそのまま持つ（空でないか、注文の明細の製品かは確かめない。
//   実装に合わせた。文書には書いていない）。
module applyStockReservation {

  import placeOrder as PO from "./place-order"

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  type OrderId = int

  /// 引き当ての結果（StockReservationOutcome）
  /// = 引き当てられた（StockWasReserved）OR 足りなかった（StockWasShort。足りなかった製品のリスト）
  type StockReservationOutcome =
    | StockWasReserved(OrderId)
    | StockWasShort({ orderId: OrderId, shortProducts: List[PO::ProductCode] })

  /// 注文の状態（OrderState）
  /// = 引き当て待ち（PendingStock）OR 確定（Confirmed）OR 取り消し（Cancelled。足りなかった製品のリストを持つ）
  type OrderState =
    | PendingStock(PO::PricedOrder)
    | Confirmed(PO::PricedOrder)
    | Cancelled({ order: PO::PricedOrder, shortProducts: List[PO::ProductCode] })

  /// 出力（成功）: 注文を確定した（OrderConfirmed）OR 注文を取り消した（OrderCancelled）
  type ApplyStockReservationEvent =
    | OrderConfirmed(PO::PricedOrder)
    | OrderCancelled({ order: PO::PricedOrder, shortProducts: List[PO::ProductCode] })

  /// 失敗: 注文が見つからない（OrderNotFound）OR すでに確定・取り消し済み（OrderAlreadyResolved）
  type ApplyStockReservationError = OrderNotFound(OrderId) | OrderAlreadyResolved(OrderId)

  /// 成功したときに、まとめて保存するもの（SaveResolvedOrder の引数）
  type Resolution = { newState: OrderState, event: ApplyStockReservationEvent }

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 注文ごとの今の状態（FindOrder。注文コンテキストの DB）
    orders: OrderId -> OrderState,
  }

  // =====================================================================
  // ステップ（substep）。文書と同じ順番
  // =====================================================================

  pure def outcomeOrderId(outcome: StockReservationOutcome): OrderId =
    match outcome {
      | StockWasReserved(orderId) => orderId
      | StockWasShort(short) => short.orderId
    }

  /// 状態が持っている注文
  pure def orderOf(state: OrderState): PO::PricedOrder =
    match state {
      | PendingStock(order) => order
      | Confirmed(order) => order
      | Cancelled(cancelled) => cancelled.order
    }

  /// ステップ1: 注文を読み込む（FindOrder）。見つからなければ、注文が見つからない（OrderNotFound）
  pure def findOrder(deps: Dependencies, orderId: OrderId): Result[OrderState, ApplyStockReservationError] =
    if (deps.orders.keys().contains(orderId)) Ok(deps.orders.get(orderId)) else Err(OrderNotFound(orderId))

  /// 引き当て待ちの注文を、引き当てられたら確定、足りなかったら取り消しにする（decide）
  pure def decide(order: PO::PricedOrder, outcome: StockReservationOutcome): Resolution =
    match outcome {
      | StockWasReserved(_) => { newState: Confirmed(order), event: OrderConfirmed(order) }
      | StockWasShort(short) => {
        newState: Cancelled({ order: order, shortProducts: short.shortProducts }),
        event: OrderCancelled({ order: order, shortProducts: short.shortProducts }),
      }
    }

  /// ステップ2: 判断する（resolve）。業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める
  pure def resolve(currentState: OrderState, outcome: StockReservationOutcome): Result[Resolution, ApplyStockReservationError] =
    match currentState {
      | PendingStock(order) => Ok(decide(order, outcome))
      | Confirmed(order) => Err(OrderAlreadyResolved(order.orderId))
      | Cancelled(cancelled) => Err(OrderAlreadyResolved(cancelled.order.orderId))
    }

  /// 在庫の引き当て結果を反映する（ApplyStockReservation）: 注文を読み込む → 判断する。保存するものを返す
  pure def applyStockReservation(deps: Dependencies, outcome: StockReservationOutcome): Result[Resolution, ApplyStockReservationError] =
    match findOrder(deps, outcomeOrderId(outcome)) {
      | Err(error) => Err(error)
      | Ok(currentState) => resolve(currentState, outcome)
    }

  // =====================================================================
  // 保存される状態（SaveResolvedOrder が、注文の新しい状態とイベントをまとめて書き込む）
  // =====================================================================

  /// 注文（注文 ID ごとの今の状態）
  var orders: OrderId -> OrderState
  /// アウトボックス（他のコンテキストに知らせるイベント）
  var outbox: List[ApplyStockReservationEvent]

  // 検査のための記録（実装にはない）: 直前の実行の結果と届いた結果、実行する前の状態
  type LastRun = NotRunYet | Applied(StockReservationOutcome) | Rejected(ApplyStockReservationError)
  var lastRun: LastRun
  var ordersBefore: OrderId -> OrderState
  var outboxBefore: List[ApplyStockReservationEvent]

  /// 受け付けた注文（PlaceOrder が引き当て待ちとして保存したもの）
  pure def placedOrder(orderId: OrderId): PO::PricedOrder = {
    orderId: orderId,
    billingAddress: 1,
    amountToBill: 80000,
    lines: [{ productCode: PO::WidgetCode(1), quantity: PO::Units(2), linePrice: 80000 }],
  }

  /// 検査を始めるときの注文: 1 と 2 は引き当て待ち。3 は保存されていない
  pure val INITIAL_ORDERS: OrderId -> OrderState =
    Map(1 -> PendingStock(placedOrder(1)), 2 -> PendingStock(placedOrder(2)))

  action init = all {
    orders' = INITIAL_ORDERS,
    outbox' = [],
    lastRun' = NotRunYet,
    ordersBefore' = INITIAL_ORDERS,
    outboxBefore' = [],
  }

  /// 1回の実行。読み込みから保存までが1つのトランザクション（注文は、同じ遷移の今の状態から読む）。
  /// 成功なら注文の新しい状態とイベントをまとめて保存する（SaveResolvedOrder）。失敗なら何も保存しない
  action runApplyStockReservation(outcome: StockReservationOutcome): bool = all {
    ordersBefore' = orders,
    outboxBefore' = outbox,
    match applyStockReservation({ orders: orders }, outcome) {
      | Ok(resolution) => all {
        orders' = orders.put(orderOf(resolution.newState).orderId, resolution.newState),
        outbox' = outbox.append(resolution.event),
        lastRun' = Applied(outcome),
      }
      | Err(error) => all {
        orders' = orders,
        outbox' = outbox,
        lastRun' = Rejected(error),
      }
    },
  }

  // =====================================================================
  // 検査で使う世界（入力の候補）
  // =====================================================================

  pure val SHORT_PRODUCT_LISTS: Set[List[PO::ProductCode]] =
    Set([PO::WidgetCode(1)], [PO::WidgetCode(1), PO::GizmoCode(1)])

  action step = {
    nondet orderId = Set(1, 2, 3).oneOf()
    nondet shortProducts = SHORT_PRODUCT_LISTS.oneOf()
    nondet outcome = Set(StockWasReserved(orderId), StockWasShort({ orderId: orderId, shortProducts: shortProducts })).oneOf()
    runApplyStockReservation(outcome)
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  pure def isPendingStock(state: OrderState): bool =
    match state {
      | PendingStock(_) => true
      | _ => false
    }

  pure def eventOrderId(event: ApplyStockReservationEvent): OrderId =
    match event {
      | OrderConfirmed(order) => order.orderId
      | OrderCancelled(cancelled) => cancelled.order.orderId
    }

  /// イベントが、保存した状態と同じことを言っているか
  pure def announces(event: ApplyStockReservationEvent, state: OrderState): bool =
    match event {
      | OrderConfirmed(order) => state == Confirmed(order)
      | OrderCancelled(cancelled) => state == Cancelled(cancelled)
    }

  pure def countEvents(events: List[ApplyStockReservationEvent], orderId: OrderId): int =
    events.select(event => eventOrderId(event) == orderId).length()

  /// 注文の状態は 引き当て待ち → 確定 OR 取り消し にだけ進む（確定・取り消し済みの注文は変わらず、注文は増えも減りもしない）
  invariant stateMovesOnlyFromPendingStock =
    orders.keys() == ordersBefore.keys() and ordersBefore.keys().forall(id =>
      val before = ordersBefore.get(id)
      val after = orders.get(id)
      after == before or (isPendingStock(before) and not(isPendingStock(after)) and orderOf(after) == orderOf(before))
    )

  /// 引き当てられたら確定、足りなかったら取り消し（届いた、足りなかった製品のリストを持つ）
  invariant resolutionFollowsOutcome =
    match lastRun {
      | Applied(outcome) => match outcome {
        | StockWasReserved(orderId) => orders.get(orderId) == Confirmed(orderOf(ordersBefore.get(orderId)))
        | StockWasShort(short) =>
          orders.get(short.orderId) == Cancelled({ order: orderOf(ordersBefore.get(short.orderId)), shortProducts: short.shortProducts })
      }
      | _ => true
    }

  /// 注文が見つからない・すでに確定・取り消し済みなら、注文もイベントも保存しない
  invariant failureSavesNothing =
    match lastRun {
      | Rejected(_) => orders == ordersBefore and outbox == outboxBefore
      | _ => true
    }

  /// 確定・取り消しした注文ごとに、イベントが1つ。引き当て待ちの注文のイベントは出さない
  invariant everyResolvedOrderIsAnnounced =
    orders.keys().forall(id => countEvents(outbox, id) == (if (isPendingStock(orders.get(id))) 0 else 1))

  /// イベントは、保存した状態と同じことを言う（確定なら OrderConfirmed、取り消しなら同じ足りなかった製品の OrderCancelled）
  invariant eventsMatchSavedState =
    outbox.foldl(true, (ok, event) => ok and orders.keys().contains(eventOrderId(event)) and announces(event, orders.get(eventOrderId(event))))

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation confirmed = match lastRun {
    | Applied(outcome) => match outcome {
      | StockWasReserved(_) => true
      | StockWasShort(_) => false
    }
    | _ => false
  }
  observation cancelled = match lastRun {
    | Applied(outcome) => match outcome {
      | StockWasReserved(_) => false
      | StockWasShort(_) => true
    }
    | _ => false
  }
  observation rejectedOrderNotFound = match lastRun {
    | Rejected(error) => match error {
      | OrderNotFound(_) => true
      | OrderAlreadyResolved(_) => false
    }
    | _ => false
  }
  observation rejectedAlreadyResolved = match lastRun {
    | Rejected(error) => match error {
      | OrderNotFound(_) => false
      | OrderAlreadyResolved(_) => true
    }
    | _ => false
  }

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  /// 引き当て待ちの注文は、在庫が引き当てられたら確定として保存し、OrderConfirmed を出す
  run pendingOrderIsConfirmedTest =
    init
      .then(runApplyStockReservation(StockWasReserved(1)))
      .expect(and {
        orders.get(1) == Confirmed(placedOrder(1)),
        orders.get(2) == PendingStock(placedOrder(2)),
        outbox == [OrderConfirmed(placedOrder(1))],
      })

  /// 引き当て待ちの注文は、在庫が足りなければ取り消しとして保存し、足りなかった製品と一緒に OrderCancelled を出す
  run pendingOrderIsCancelledWhenStockIsShortTest =
    val short = { orderId: 1, shortProducts: [PO::WidgetCode(1)] }
    init
      .then(runApplyStockReservation(StockWasShort(short)))
      .expect(and {
        orders.get(1) == Cancelled({ order: placedOrder(1), shortProducts: [PO::WidgetCode(1)] }),
        outbox == [OrderCancelled({ order: placedOrder(1), shortProducts: [PO::WidgetCode(1)] })],
      })

  /// 保存されていない注文なら OrderNotFound で、何も保存しない
  run unknownOrderIsNotFoundTest =
    init
      .then(runApplyStockReservation(StockWasReserved(3)))
      .expect(and { lastRun == Rejected(OrderNotFound(3)), orders == INITIAL_ORDERS, outbox == [] })

  /// 確定済みの注文に結果がもう一度届いたら OrderAlreadyResolved で、取り消しにはしない
  run confirmedOrderIsNotChangedAgainTest =
    init
      .then(runApplyStockReservation(StockWasReserved(1)))
      .then(runApplyStockReservation(StockWasShort({ orderId: 1, shortProducts: [PO::WidgetCode(1)] })))
      .expect(and {
        lastRun == Rejected(OrderAlreadyResolved(1)),
        orders.get(1) == Confirmed(placedOrder(1)),
        outbox == [OrderConfirmed(placedOrder(1))],
      })

  /// 取り消し済みの注文に結果がもう一度届いても、確定にはしない
  run cancelledOrderIsNotConfirmedLaterTest =
    init
      .then(runApplyStockReservation(StockWasShort({ orderId: 2, shortProducts: [PO::WidgetCode(1)] })))
      .then(runApplyStockReservation(StockWasReserved(2)))
      .expect(and {
        lastRun == Rejected(OrderAlreadyResolved(2)),
        orders.get(2) == Cancelled({ order: placedOrder(2), shortProducts: [PO::WidgetCode(1)] }),
        outbox.length() == 1,
      })
}
