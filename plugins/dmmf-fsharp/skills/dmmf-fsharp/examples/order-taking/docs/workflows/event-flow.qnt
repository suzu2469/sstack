// コンテキストをまたぐ流れ（注文 → 在庫 → 注文、と確認メール）の形式仕様
//
// 流れの説明は README.md の「イベントのつながり」と、各ワークフローの文書。各ワークフローの判断は、それぞれの仕様
// （place-order.qnt、reserve-stock.qnt、apply-stock-reservation.qnt、acknowledge-order.qnt）を import して使い、
// ここでは書き直さない。ここに書くのは、DB・アウトボックス・配信・受け取る側のハンドラーと、守る性質。
// 検査（このフォルダーで実行する）:
//   quint typecheck event-flow.qnt
//   quint test event-flow.qnt
//   quint run event-flow.qnt --max-steps=20 --max-samples=10000
//
// 仕様に書いたこと / 書かなかったこと:
// - 各コンテキストの DB（状態・アウトボックスと配信済みの印・処理済みのメッセージ）を1つの var にし、1回の
//   トランザクションを、その var への1回の書き込みで表す（ルール15）。1つの遷移で書き込む DB は1つだけ。
// - メッセージ ID は、送る側のアウトボックスでの番号で表す。
// - アウトボックスの配信は、配信済みでないメッセージを1件選び、受け取るハンドラーすべてに渡す。すべてのハンドラーが
//   処理し終え、どのハンドラーも「あとで送り直す」と答えなければ、配信済みにする。そうでなければ配信済みにせず、
//   次の配信でもう一度届ける。送り直しを待つメッセージがあっても、ほかのメッセージは配信する。
// - 配信は途中で落ちうる（ハンドラーとハンドラーの間、配信済みにする前）。落ちたメッセージは配信済みにならないので、
//   また届く。こうして同じメッセージが2回以上届く（少なくとも1回の配信）。届かないまま終わる実行もあるが、
//   守る性質は「起きてはいけないこと」だけなので、それでよい。
// - 在庫を引き当てる・在庫の引き当て結果を反映するハンドラーは、ワークフローの保存と処理済みの記録を1つの
//   トランザクションで書き、処理済みのメッセージは捨てる。ワークフローがエラーを返しても処理済みにする。
// - 確認メールのハンドラーはトランザクションで包まず、処理済みの記録も使わない。送信と記録を別の遷移にし、
//   その間で落ちる遷移（crashBetweenSendAndRecord）も書いた。送信サービスが受け付けなかったら（NotSent）、
//   何も記録せず「あとで送り直す」と答える（回数の上限は書かない。このお手本では決めていない）。
// - 受け取る側のない BillableOrderPlaced、OrderConfirmed、OrderCancelled、OrderAcknowledgmentSent の配信は書かない
//   （請求と他のコンテキストは、このお手本にはない）。
// - 前提: 配信は1件ずつ順に行う（実装の outbox-relay と同じ）。
// - 前提: 注文 ID は注文ごとに新しい（place-order.qnt と同じ。step の条件）。
// - 前提: 確認メールのハンドラーが注文を見つけられない（OrderNotFound）ときは、記録だけ残して終える（送り直さない）。
//   OrderPlaced と注文は同じトランザクションで保存するので、この仕様では起きない。
module eventFlow {

  import placeOrder as PO from "./place-order"
  import reserveStock as RS from "./reserve-stock"
  import applyStockReservation as ASR from "./apply-stock-reservation"
  import acknowledgeOrder as AO from "./acknowledge-order"

  // =====================================================================
  // データ（data）
  // =====================================================================

  type OrderId = int

  /// 注文コンテキストのアウトボックスに記録するイベント（3つのワークフローが出すもの）
  type OrderingEvent =
    | FromPlaceOrder(PO::PlaceOrderEvent)
    | FromApplyStockReservation(ASR::ApplyStockReservationEvent)
    | FromAcknowledgeOrder(AO::OrderAcknowledgmentSent)

  /// 注文コンテキストの DB。1回のトランザクションで、まとめて書き込む
  type OrderingDatabase = {
    // 注文（注文 ID ごとの今の状態）
    orders: OrderId -> ASR::OrderState,
    // アウトボックス。メッセージ ID はリストの番号
    outbox: List[OrderingEvent],
    // 配信済みのメッセージ（アウトボックスの番号）
    dispatched: Set[int],
    // 処理済みのメッセージ（在庫のアウトボックスの番号。在庫の引き当て結果を反映するハンドラーが記録する）
    processed: Set[int],
    // 確認メールを送った注文（送ったことの記録。WasAcknowledged が読み、SaveAcknowledgment が書く）
    acknowledgedOrders: Set[OrderId],
  }

  /// 在庫コンテキストの DB。1回のトランザクションで、まとめて書き込む
  type InventoryDatabase = {
    // 製品ごとの在庫数
    stock: RS::StockProductCode -> int,
    // アウトボックス。メッセージ ID はリストの番号
    outbox: List[RS::ReserveStockEvent],
    // 配信済みのメッセージ（アウトボックスの番号）
    dispatched: Set[int],
    // 処理済みのメッセージ（注文のアウトボックスの番号。在庫を引き当てるハンドラーが記録する）
    processed: Set[int],
  }

  /// どのコンテキストのアウトボックスか
  type Source = OrderingOutbox | InventoryOutbox

  /// メッセージを受け取るハンドラー
  type Handler = ReserveStockHandler | ApplyStockReservationHandler | AcknowledgeOrderHandler

  /// 1件のメッセージの配信: どのメッセージを、どのハンドラーがまだ処理していないか、「あとで送り直す」と答えたハンドラーがあったか
  type Delivery = { source: Source, messageId: int, waitingFor: Set[Handler], retryLater: bool }

  /// アウトボックスの配信の今の状態（配信の処理の中だけにある。DB にはない）
  /// = 配信していない（Idle）OR 1件を配信している途中（Delivering）
  type Relay = Idle | Delivering(Delivery)

  // =====================================================================
  // 腐敗防止層（ルール12）。受け取る側が、相手のイベントを自分の言葉に変換する
  // =====================================================================

  /// 注文の製品コード → 在庫の製品コード
  pure def toStockProductCode(code: PO::ProductCode): RS::StockProductCode =
    match code {
      | WidgetCode(number) => RS::WidgetStockCode(number)
      | GizmoCode(number) => RS::GizmoStockCode(number)
    }

  /// 注文の数量 → 在庫の数量（個数はそのまま、重さは 0.01kg 単位のまま）
  pure def toStockQuantity(quantity: PO::OrderQuantity): int =
    match quantity {
      | Units(count) => count
      | Kilograms(weight) => weight
    }

  /// OrderPlaced の注文 → 引き当てのコマンド（ReserveStockCommand）
  pure def toReserveStockCommand(order: PO::PricedOrder): RS::ReserveStockCommand = {
    orderId: RS::OrderIdText(order.orderId),
    lines: order.lines.foldl([], (lines, line) => lines.append({
      productCode: RS::StockProductCodeText(toStockProductCode(line.productCode)),
      quantity: toStockQuantity(line.quantity),
    })),
  }

  /// 在庫の製品コード → 注文の製品コード
  pure def toProductCode(code: RS::StockProductCode): PO::ProductCode =
    match code {
      | WidgetStockCode(number) => PO::WidgetCode(number)
      | GizmoStockCode(number) => PO::GizmoCode(number)
    }

  /// StockReserved / StockReservationFailed → 引き当ての結果（StockReservationOutcome）
  pure def toStockReservationOutcome(event: RS::ReserveStockEvent): ASR::StockReservationOutcome =
    match event {
      | StockReserved(reserved) => ASR::StockWasReserved(reserved.order)
      | StockReservationFailed(failed) => ASR::StockWasShort({
        orderId: failed.order,
        shortProducts: failed.shortProducts.foldl([], (codes, code) => codes.append(toProductCode(code))),
      })
    }

  // =====================================================================
  // 状態
  // =====================================================================

  /// 注文コンテキストの DB
  var ordering: OrderingDatabase
  /// 在庫コンテキストの DB
  var inventory: InventoryDatabase
  /// アウトボックスの配信の今の状態
  var relay: Relay
  /// 外の世界: 送信サービスが受け付けた確認メール（宛先の注文 ID）。実装の状態ではない
  var sentMails: List[OrderId]
  /// 確認メールのハンドラーが、送ってからまだ記録していない確認メール（処理の途中。DB にはない。空か1つ）
  var sentNotRecorded: Set[AO::OrderAcknowledgmentSent]

  // 検査のための記録（実装にはない）: 送信と記録の間で落ちた回数、送信サービスが受け付けなかったことのある注文、
  // 直前の遷移の前の注文の状態、直前の遷移
  type LastStep =
    | Started
    | PlaceOrderRan
    | PlaceOrderRejected
    | DeliveryStarted
    | ReserveStockRan
    | ReserveStockRejected
    | DuplicateOrderPlacedDropped
    | ApplyStockReservationRan
    | DuplicateStockEventDropped
    | AcknowledgeOrderRan(AO::Result[AO::AcknowledgeOrderResult, AO::AcknowledgeOrderError])
    | AcknowledgmentRecorded
    | CrashedBetweenSendAndRecord
    | CrashedDuringDelivery
    | MarkedDispatched
    | LeftPendingForRetry
  var crashesAfterSend: OrderId -> int
  var refusedMailOrders: Set[OrderId]
  var ordersBefore: OrderId -> ASR::OrderState
  var lastStep: LastStep

  /// 送信と記録の間で落ちた回数（注文ごと。まだ落ちていなければ0）
  def crashesOf(orderId: OrderId): int =
    if (crashesAfterSend.keys().contains(orderId)) crashesAfterSend.get(orderId) else 0

  /// 検査を始めるときの在庫数（W1 が 3個、G1 が 6kg = 0.01kg 単位で 600）
  pure val INITIAL_STOCK: RS::StockProductCode -> int = Map(RS::WidgetStockCode(1) -> 3, RS::GizmoStockCode(1) -> 600)

  action init = all {
    ordering' = { orders: Map(), outbox: [], dispatched: Set(), processed: Set(), acknowledgedOrders: Set() },
    inventory' = { stock: INITIAL_STOCK, outbox: [], dispatched: Set(), processed: Set() },
    relay' = Idle,
    sentMails' = [],
    sentNotRecorded' = Set(),
    crashesAfterSend' = Map(),
    refusedMailOrders' = Set(),
    ordersBefore' = Map(),
    lastStep' = Started,
  }

  /// 注文のアウトボックスの OrderPlaced（メッセージ ID → 注文）
  pure def orderPlacedMessages(outbox: List[OrderingEvent]): int -> PO::PricedOrder =
    outbox.indices().fold(Map(), (messages, messageId) => match outbox[messageId] {
      | FromPlaceOrder(event) => match event {
        | OrderPlaced(order) => messages.put(messageId, order)
        | BillableOrderPlaced(_) => messages
      }
      | _ => messages
    })

  /// 受け取るハンドラー（注文のアウトボックスで配信するのは OrderPlaced だけ、在庫のアウトボックスは引き当ての結果だけ）
  pure def handlersOf(source: Source): Set[Handler] =
    match source {
      | OrderingOutbox => Set(ReserveStockHandler, AcknowledgeOrderHandler)
      | InventoryOutbox => Set(ApplyStockReservationHandler)
    }

  /// 配信済みでない（これから配信する）メッセージ
  def pendingMessages(source: Source): Set[int] =
    match source {
      | OrderingOutbox => orderPlacedMessages(ordering.outbox).keys().exclude(ordering.dispatched)
      | InventoryOutbox => inventory.outbox.indices().exclude(inventory.dispatched)
    }

  /// 配信している途中のメッセージ。配信していなければ、どのハンドラーも待っていない空の配信として読む
  pure def currentDelivery(r: Relay): Delivery =
    match r {
      | Delivering(delivery) => delivery
      | Idle => { source: OrderingOutbox, messageId: -1, waitingFor: Set(), retryLater: false }
    }

  /// ハンドラーが処理し終えた（「あとで送り直す」と答えたら retryLater）
  pure def handlerFinished(r: Relay, handler: Handler, retryLater: bool): Relay =
    match r {
      | Delivering(delivery) => Delivering({
        ...delivery,
        waitingFor: delivery.waitingFor.exclude(Set(handler)),
        retryLater: delivery.retryLater or retryLater,
      })
      | Idle => Idle
    }

  // =====================================================================
  // 遷移（action）。1つの遷移が、1つのトランザクション（または外の世界への1回の働きかけ）
  // =====================================================================

  /// 注文を受け付ける（PlaceOrder）。注文（引き当て待ち）とイベントを、注文コンテキストの1つのトランザクションで保存する
  action placeOrder(input: PO::UnvalidatedOrder): bool = all {
    match PO::placeOrder(PO::DEPS, input) {
      | Ok(placed) => all {
        ordering' = {
          ...ordering,
          orders: ordering.orders.put(placed.order.orderId, ASR::PendingStock(placed.order)),
          outbox: ordering.outbox.concat(placed.events.foldl([], (events, event) => events.append(FromPlaceOrder(event)))),
        },
        lastStep' = PlaceOrderRan,
      }
      // 検証エラー・価格計算エラーなら何も保存しない（place-order.qnt で確かめた）
      | Err(_) => all { ordering' = ordering, lastStep' = PlaceOrderRejected }
    },
    inventory' = inventory,
    relay' = relay,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 配信を始める: 配信済みでないメッセージを1件選び、受け取るハンドラーすべてに渡す準備をする
  action startDelivery(source: Source, messageId: int): bool = all {
    // 配信は1件ずつ
    relay == Idle,
    pendingMessages(source).contains(messageId),
    relay' = Delivering({ source: source, messageId: messageId, waitingFor: handlersOf(source), retryLater: false }),
    lastStep' = DeliveryStarted,
    ordering' = ordering,
    inventory' = inventory,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 在庫コンテキストに OrderPlaced が届く（在庫を引き当てるハンドラー。1つのトランザクション）。
  /// 処理済みなら捨てる。まだなら ReserveStock を実行し、引き当て後の在庫数・イベント・処理済みの記録をまとめて書き込む
  action deliverToReserveStock: bool = all {
    currentDelivery(relay).waitingFor.contains(ReserveStockHandler),
    val messageId = currentDelivery(relay).messageId
    if (inventory.processed.contains(messageId)) all {
      inventory' = inventory,
      lastStep' = DuplicateOrderPlacedDropped,
    } else {
      val order = orderPlacedMessages(ordering.outbox).get(messageId)
      // 在庫数は、同じトランザクションの今の在庫から読む（GetAvailableStock）
      match RS::reserveStock({ availableStock: inventory.stock }, toReserveStockCommand(order)) {
        | Ok(saved) => all {
          inventory' = {
            ...inventory,
            stock: RS::saveStockLevels(inventory.stock, saved.stock),
            outbox: inventory.outbox.append(saved.event),
            processed: inventory.processed.union(Set(messageId)),
          },
          lastStep' = ReserveStockRan,
        }
        // ドメインのエラーは、もう一度届いても結果が同じなので、処理済みにして記録だけ残す
        | Err(_) => all {
          inventory' = { ...inventory, processed: inventory.processed.union(Set(messageId)) },
          lastStep' = ReserveStockRejected,
        }
      }
    },
    relay' = handlerFinished(relay, ReserveStockHandler, false),
    ordering' = ordering,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 注文コンテキストに StockReserved / StockReservationFailed が届く（在庫の引き当て結果を反映するハンドラー。
  /// 1つのトランザクション）。処理済みなら捨てる。まだなら ApplyStockReservation を実行し、注文の新しい状態・イベント・
  /// 処理済みの記録をまとめて書き込む
  action deliverToApplyStockReservation: bool = all {
    currentDelivery(relay).waitingFor.contains(ApplyStockReservationHandler),
    val messageId = currentDelivery(relay).messageId
    if (ordering.processed.contains(messageId)) all {
      ordering' = ordering,
      lastStep' = DuplicateStockEventDropped,
    } else {
      val outcome = toStockReservationOutcome(inventory.outbox[messageId])
      match ASR::applyStockReservation({ orders: ordering.orders }, outcome) {
        | Ok(resolution) => all {
          ordering' = {
            ...ordering,
            orders: ordering.orders.put(ASR::orderOf(resolution.newState).orderId, resolution.newState),
            outbox: ordering.outbox.append(FromApplyStockReservation(resolution.event)),
            processed: ordering.processed.union(Set(messageId)),
          },
          lastStep' = ApplyStockReservationRan,
        }
        // OrderNotFound・OrderAlreadyResolved も、処理済みにして記録だけ残す
        | Err(_) => all {
          ordering' = { ...ordering, processed: ordering.processed.union(Set(messageId)) },
          lastStep' = ApplyStockReservationRan,
        }
      }
    },
    relay' = handlerFinished(relay, ApplyStockReservationHandler, false),
    inventory' = inventory,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 確認メールのハンドラーに OrderPlaced が届く（トランザクションで包まない。処理済みの記録も使わない）。
  /// AcknowledgeOrder を実行する。送信サービスが受け付けたら、メールはもう外の世界に出ていて、記録は次の遷移で書く。
  /// 受け付けなかったら（NotSent）、何も記録せず「あとで送り直す」と答える
  action deliverToAcknowledgeOrder(mailServiceAccepts: bool): bool = all {
    currentDelivery(relay).waitingFor.contains(AcknowledgeOrderHandler),
    sentNotRecorded == Set(),
    val order = orderPlacedMessages(ordering.outbox).get(currentDelivery(relay).messageId)
    val deps = {
      // 注文の状態は問わない（どの状態でも送る）
      orders: ordering.orders.keys().mapBy(id => ASR::orderOf(ordering.orders.get(id))),
      acknowledgedOrders: ordering.acknowledgedOrders,
      mailServiceAccepts: mailServiceAccepts,
    }
    val result = AO::acknowledgeOrder(deps, { orderId: order.orderId })
    all {
      match result {
        | Ok(acknowledged) => match acknowledged {
          // 送った。ハンドラーは、送ったことを記録するまで終わらない
          | AcknowledgmentSent(acknowledgment) => all {
            sentMails' = sentMails.append(acknowledgment.orderId),
            sentNotRecorded' = Set(acknowledgment),
            relay' = relay,
            refusedMailOrders' = refusedMailOrders,
          }
          | AlreadyAcknowledged => all {
            sentMails' = sentMails,
            sentNotRecorded' = sentNotRecorded,
            relay' = handlerFinished(relay, AcknowledgeOrderHandler, false),
            refusedMailOrders' = refusedMailOrders,
          }
          // 送信サービスが受け付けなかった。「あとで送り直す」と答える
          | NotSent => all {
            sentMails' = sentMails,
            sentNotRecorded' = sentNotRecorded,
            relay' = handlerFinished(relay, AcknowledgeOrderHandler, true),
            refusedMailOrders' = refusedMailOrders.union(Set(order.orderId)),
          }
        }
        // 注文が見つからない（この仕様では起きない）。記録だけ残して終える
        | Err(_) => all {
          sentMails' = sentMails,
          sentNotRecorded' = sentNotRecorded,
          relay' = handlerFinished(relay, AcknowledgeOrderHandler, false),
          refusedMailOrders' = refusedMailOrders,
        }
      },
      lastStep' = AcknowledgeOrderRan(result),
    },
    ordering' = ordering,
    inventory' = inventory,
    crashesAfterSend' = crashesAfterSend,
    ordersBefore' = ordering.orders,
  }

  /// 送ったことを保存する（SaveAcknowledgment）。送ったことの記録と OrderAcknowledgmentSent を、
  /// 注文コンテキストの1つのトランザクションで書き込む。これで確認メールのハンドラーは処理し終える
  action recordAcknowledgment(acknowledgment: AO::OrderAcknowledgmentSent): bool = all {
    sentNotRecorded.contains(acknowledgment),
    ordering' = {
      ...ordering,
      acknowledgedOrders: ordering.acknowledgedOrders.union(Set(acknowledgment.orderId)),
      outbox: ordering.outbox.append(FromAcknowledgeOrder(acknowledgment)),
    },
    sentNotRecorded' = Set(),
    relay' = handlerFinished(relay, AcknowledgeOrderHandler, false),
    lastStep' = AcknowledgmentRecorded,
    inventory' = inventory,
    sentMails' = sentMails,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 送信と記録の間で落ちる。送ったことは記録されず、メッセージは配信済みにならないので、後でもう一度届く
  action crashBetweenSendAndRecord(acknowledgment: AO::OrderAcknowledgmentSent): bool = all {
    sentNotRecorded.contains(acknowledgment),
    sentNotRecorded' = Set(),
    relay' = Idle,
    crashesAfterSend' = crashesAfterSend.put(acknowledgment.orderId, crashesOf(acknowledgment.orderId) + 1),
    lastStep' = CrashedBetweenSendAndRecord,
    ordering' = ordering,
    inventory' = inventory,
    sentMails' = sentMails,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 配信の途中で落ちる（ハンドラーとハンドラーの間、または配信済みにする前）。メッセージは配信済みにならないので、
  /// 後でもう一度届く
  action crashDuringDelivery: bool = all {
    relay != Idle,
    sentNotRecorded == Set(),
    relay' = Idle,
    lastStep' = CrashedDuringDelivery,
    ordering' = ordering,
    inventory' = inventory,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  /// 配信を終える: すべてのハンドラーが処理し終えたら、どれも「あとで送り直す」と答えていなければ、送る側の
  /// アウトボックスで配信済みにする（そのコンテキストの1つのトランザクション）。答えていれば配信済みにしない
  action finishDelivery: bool = all {
    relay != Idle,
    currentDelivery(relay).waitingFor == Set(),
    val delivery = currentDelivery(relay)
    if (delivery.retryLater) all {
      ordering' = ordering,
      inventory' = inventory,
      lastStep' = LeftPendingForRetry,
    } else all {
      ordering' = if (delivery.source == OrderingOutbox)
        { ...ordering, dispatched: ordering.dispatched.union(Set(delivery.messageId)) } else ordering,
      inventory' = if (delivery.source == InventoryOutbox)
        { ...inventory, dispatched: inventory.dispatched.union(Set(delivery.messageId)) } else inventory,
      lastStep' = MarkedDispatched,
    },
    relay' = Idle,
    sentMails' = sentMails,
    sentNotRecorded' = sentNotRecorded,
    crashesAfterSend' = crashesAfterSend,
    refusedMailOrders' = refusedMailOrders,
    ordersBefore' = ordering.orders,
  }

  // =====================================================================
  // 検査で使う世界（入力の候補）
  // =====================================================================

  pure def widgetLine(number: int, count: int): PO::UnvalidatedOrderLine =
    { productCode: PO::ProductCodeText(PO::WidgetCode(number)), quantity: count }
  pure def gizmoLine(number: int, weight: int): PO::UnvalidatedOrderLine =
    { productCode: PO::ProductCodeText(PO::GizmoCode(number)), quantity: weight }

  /// 注文の明細の候補（在庫は W1 が 3個、G1 が 6kg）
  pure val ORDER_LINES: Set[List[PO::UnvalidatedOrderLine]] = Set(
    // W1 を2個（2つ目の注文は足りなくなる）
    [widgetLine(1, 2)],
    // 同じ製品を2行（在庫では合計して引き当てる）
    [widgetLine(1, 1), widgetLine(1, 1)],
    // G1 を 5kg
    [gizmoLine(1, 500)],
    // 在庫に記録のない製品（足りなかったになる）
    [widgetLine(3, 1)],
    // 明細のない注文
    [],
  )

  action step = any {
    {
      nondet orderId = Set(1, 2, 3).oneOf()
      nondet lines = ORDER_LINES.oneOf()
      all {
        // 前提: 注文 ID は注文ごとに新しい
        not(ordering.orders.keys().contains(orderId)),
        placeOrder({ ...PO::VALID_ORDER, orderId: orderId, lines: lines }),
      }
    },
    {
      nondet messageId = pendingMessages(OrderingOutbox).oneOf()
      startDelivery(OrderingOutbox, messageId)
    },
    {
      nondet messageId = pendingMessages(InventoryOutbox).oneOf()
      startDelivery(InventoryOutbox, messageId)
    },
    deliverToReserveStock,
    deliverToApplyStockReservation,
    {
      nondet mailServiceAccepts = Set(true, false).oneOf()
      deliverToAcknowledgeOrder(mailServiceAccepts)
    },
    {
      nondet acknowledgment = sentNotRecorded.oneOf()
      recordAcknowledgment(acknowledgment)
    },
    {
      nondet acknowledgment = sentNotRecorded.oneOf()
      crashBetweenSendAndRecord(acknowledgment)
    },
    crashDuringDelivery,
    finishDelivery,
  }

  // =====================================================================
  // 守る性質（invariant）。重複した配信と、途中で落ちる場合があっても成り立つこと
  // =====================================================================

  pure def isConfirmed(state: ASR::OrderState): bool =
    match state {
      | Confirmed(_) => true
      | _ => false
    }

  pure def isCancelled(state: ASR::OrderState): bool =
    match state {
      | Cancelled(_) => true
      | _ => false
    }

  pure def reservationOrderId(event: RS::ReserveStockEvent): OrderId =
    match event {
      | StockReserved(reserved) => reserved.order
      | StockReservationFailed(failed) => failed.order
    }

  /// ある注文の引き当ての結果（StockReserved と StockReservationFailed）の数
  pure def countReservationResults(events: List[RS::ReserveStockEvent], orderId: OrderId): int =
    events.select(event => reservationOrderId(event) == orderId).length()

  /// ある注文の StockReserved の明細（StockReserved ごとに1つ）
  pure def reservedLinesOf(events: List[RS::ReserveStockEvent], orderId: OrderId): List[List[RS::ReservationLine]] =
    events.foldl([], (found, event) => match event {
      | StockReserved(reserved) => if (reserved.order == orderId) found.append(reserved.lines) else found
      | StockReservationFailed(_) => found
    })

  /// すべての StockReserved で、ある製品を引き当てた数量の合計
  pure def reservedQuantityOf(events: List[RS::ReserveStockEvent], productCode: RS::StockProductCode): int =
    events.foldl(0, (total, event) => match event {
      | StockReserved(reserved) => total + RS::linesTotal(reserved.lines, productCode)
      | StockReservationFailed(_) => total
    })

  /// 注文の明細に出てくる製品（在庫の製品コードで）
  pure def stockProductsOf(order: PO::PricedOrder): Set[RS::StockProductCode] =
    order.lines.foldl(Set(), (codes, line) => codes.union(Set(toStockProductCode(line.productCode))))

  /// 注文の明細のうち、ある製品の数量の合計（個数、または 0.01kg 単位の重さ）。数量は腐敗防止層を通さずに数える
  pure def orderedQuantityOf(order: PO::PricedOrder, productCode: RS::StockProductCode): int =
    order.lines.foldl(0, (total, line) =>
      if (toStockProductCode(line.productCode) != productCode) total
      else match line.quantity {
        | Units(count) => total + count
        | Kilograms(weight) => total + weight
      })

  pure def countAcknowledgmentEvents(events: List[OrderingEvent], orderId: OrderId): int =
    events.select(event => match event {
      | FromAcknowledgeOrder(acknowledgment) => acknowledgment.orderId == orderId
      | _ => false
    }).length()

  /// 配信済みにした OrderPlaced（メッセージ ID）
  val dispatchedOrderPlaced: Set[int] = orderPlacedMessages(ordering.outbox).keys().intersect(ordering.dispatched)

  /// 在庫数は負にならない
  invariant stockNeverNegative = inventory.stock.keys().forall(code => inventory.stock.get(code) >= 0)

  /// 同じ OrderPlaced が何度届いても、在庫を引き当てるのは注文ごとに1回まで（引き当ての結果のイベントは注文ごとに1つまで）
  invariant stockReservedAtMostOncePerOrder =
    inventory.outbox.foldl(true, (ok, event) => ok and countReservationResults(inventory.outbox, reservationOrderId(event)) == 1)

  /// 在庫から減った量は、StockReserved の明細の合計と同じ（ほかの理由では減らない）
  invariant stockTakenOnlyByStockReserved =
    INITIAL_STOCK.keys().union(inventory.stock.keys()).forall(code =>
      RS::stockOf(INITIAL_STOCK, code) - RS::stockOf(inventory.stock, code) == reservedQuantityOf(inventory.outbox, code))

  /// 確定した注文は、その数量をちょうど1回、在庫から引いている（StockReserved が1つで、明細の合計が注文と同じ）
  invariant confirmedOrderTookItsQuantitiesOnce =
    ordering.orders.keys().forall(id => match ordering.orders.get(id) {
      | Confirmed(order) =>
        val reservations = reservedLinesOf(inventory.outbox, id)
        reservations.length() == 1 and stockProductsOf(order).forall(code =>
          RS::linesTotal(reservations[0], code) == orderedQuantityOf(order, code))
      | _ => true
    })

  /// 取り消した注文は、在庫から何も引いていない（その注文の StockReserved がない）
  invariant cancelledOrderTookNothing =
    ordering.orders.keys().forall(id => match ordering.orders.get(id) {
      | Cancelled(_) => reservedLinesOf(inventory.outbox, id) == []
      | _ => true
    })

  /// 注文の状態は 引き当て待ち → 確定 OR 取り消し にしか進まない（新しい注文は引き当て待ちから始まり、注文は消えない）
  invariant orderStateOnlyMovesForward = and {
    ordersBefore.keys().forall(id => ordering.orders.keys().contains(id) and {
      val before = ordersBefore.get(id)
      val after = ordering.orders.get(id)
      after == before or and {
        ASR::isPendingStock(before),
        not(ASR::isPendingStock(after)),
        ASR::orderOf(after) == ASR::orderOf(before),
      }
    }),
    ordering.orders.keys().forall(id => ordersBefore.keys().contains(id) or ASR::isPendingStock(ordering.orders.get(id))),
  }

  /// 受け付けた注文の OrderPlaced は、在庫の引き当てで検証エラーにならない（在庫が処理済みにした OrderPlaced には、
  /// その注文の引き当ての結果がある。結果は注文に届くので、注文は引き当て待ちのまま残らない）
  invariant placedOrderIsNeverRejectedByReserveStock =
    inventory.processed.forall(messageId => and {
      orderPlacedMessages(ordering.outbox).keys().contains(messageId),
      countReservationResults(inventory.outbox, orderPlacedMessages(ordering.outbox).get(messageId).orderId) == 1,
    })

  /// 確認メールを送ったことを記録していない注文の OrderPlaced は、配信済みにならない（送り直す）
  invariant unacknowledgedOrderPlacedIsNotDispatched =
    dispatchedOrderPlaced.forall(messageId =>
      ordering.acknowledgedOrders.contains(orderPlacedMessages(ordering.outbox).get(messageId).orderId))

  /// 配信済みのメッセージは、処理済みの記録を持つ受け取る側がすべて処理している
  /// （OrderPlaced は在庫の引き当て、StockReserved / StockReservationFailed は引き当て結果の反映）
  invariant dispatchedOnlyAfterReceiversProcessed = and {
    dispatchedOrderPlaced.subseteq(inventory.processed),
    inventory.dispatched.subseteq(ordering.processed),
  }

  /// 確認メールは注文ごとに1回だけ。ただし、送信と記録の間で落ちた回数だけ、余分に送られうる
  invariant mailSentOnceUnlessCrashed =
    AO::toSet(sentMails).forall(id => AO::countMails(sentMails, id) <= 1 + crashesOf(id))

  /// 送ったことの記録（OrderAcknowledgmentSent）は、落ちた場合も含めて、注文ごとに1つまで
  invariant acknowledgmentRecordedAtMostOncePerOrder =
    ordering.outbox.foldl(true, (ok, event) => ok and match event {
      | FromAcknowledgeOrder(acknowledgment) => countAcknowledgmentEvents(ordering.outbox, acknowledgment.orderId) == 1
      | _ => true
    })

  /// 送ったことの記録がある注文には、確認メールが送られている
  invariant acknowledgedOrdersWereMailed = ordering.acknowledgedOrders.subseteq(AO::toSet(sentMails))

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation orderConfirmedAndAcknowledged =
    ordering.orders.keys().exists(id => isConfirmed(ordering.orders.get(id)) and ordering.acknowledgedOrders.contains(id))
  observation orderCancelled = ordering.orders.keys().exists(id => isCancelled(ordering.orders.get(id)))
  /// 明細のない注文は受け付けない
  observation emptyOrderRejected = lastStep == PlaceOrderRejected
  observation duplicateOrderPlacedDropped = lastStep == DuplicateOrderPlacedDropped
  observation duplicateStockEventDropped = lastStep == DuplicateStockEventDropped
  observation mailNotSent = lastStep == AcknowledgeOrderRan(AO::Ok(AO::NotSent))
  observation alreadyAcknowledged = lastStep == AcknowledgeOrderRan(AO::Ok(AO::AlreadyAcknowledged))
  observation messageDispatched = lastStep == MarkedDispatched
  /// 確認メールのハンドラーが「あとで送り直す」と答え、OrderPlaced を配信済みにしなかった
  observation orderPlacedLeftPendingForRetry = lastStep == LeftPendingForRetry
  /// 送信サービスが一度受け付けなかった確認メールを、送り直して記録した
  observation refusedMailSentLater = ordering.acknowledgedOrders.exists(id => refusedMailOrders.contains(id))
  /// 取り消した注文にも、確認メールを送る（注文の状態は問わない）
  observation mailSentForCancelledOrder = match lastStep {
    | AcknowledgeOrderRan(result) => ordering.orders.keys().exists(id =>
      result == AO::Ok(AO::AcknowledgmentSent({ orderId: id })) and isCancelled(ordering.orders.get(id)))
    | _ => false
  }
  /// 送信と記録の間で落ちたあと、もう一度届いて、確認メールが2回送られた（文書の「決めたこと」にある危険）
  observation secondMailAfterCrash = AO::toSet(sentMails).exists(id => AO::countMails(sentMails, id) >= 2)

  // =====================================================================
  // シナリオ（run）。文書の流れと、重複した配信・途中で落ちる場合・送り直す場合
  // =====================================================================

  /// 注文 1（place-order.qnt の正しい注文。W1 を2個）。アウトボックスは 0: OrderPlaced、1: BillableOrderPlaced
  pure val ORDER_1: PO::UnvalidatedOrder = PO::VALID_ORDER

  /// 注文を受け付け、在庫を引き当て、確認メールを1回送り、注文を確定する。メッセージはどちらも配信済みになる
  run orderIsReservedConfirmedAndAcknowledgedTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .then(deliverToAcknowledgeOrder(true))
      .then(recordAcknowledgment({ orderId: 1 }))
      .then(finishDelivery)
      .then(startDelivery(InventoryOutbox, 0))
      .then(deliverToApplyStockReservation)
      .then(finishDelivery)
      .expect(and {
        ordering.orders.get(1) == ASR::Confirmed(ASR::placedOrder(1)),
        inventory.stock.get(RS::WidgetStockCode(1)) == 1,
        sentMails == [1],
        ordering.acknowledgedOrders == Set(1),
        ordering.dispatched == Set(0),
        inventory.dispatched == Set(0),
      })

  /// 同じ OrderPlaced が2回届いても、在庫は1回しか減らない（2回目は処理済みとして捨てる）。StockReserved の2回目も同じ
  run duplicateOrderPlacedReducesStockOnceTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      // 配信済みにする前に落ちたので、次の配信でもう一度届く
      .then(crashDuringDelivery)
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .expect(and {
        lastStep == DuplicateOrderPlacedDropped,
        inventory.stock.get(RS::WidgetStockCode(1)) == 1,
        inventory.outbox.length() == 1,
      })
      .then(crashDuringDelivery)
      .then(startDelivery(InventoryOutbox, 0))
      .then(deliverToApplyStockReservation)
      .then(crashDuringDelivery)
      .then(startDelivery(InventoryOutbox, 0))
      .then(deliverToApplyStockReservation)
      .expect(and {
        lastStep == DuplicateStockEventDropped,
        ordering.orders.get(1) == ASR::Confirmed(ASR::placedOrder(1)),
      })

  /// 在庫が足りなければ、注文は取り消され、在庫は減らない
  run shortStockCancelsOrderAndKeepsStockTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .then(crashDuringDelivery)
      // 注文 2 のアウトボックスは 2: OrderPlaced、3: BillableOrderPlaced
      .then(placeOrder({ ...ORDER_1, orderId: 2 }))
      .then(startDelivery(OrderingOutbox, 2))
      .then(deliverToReserveStock)
      .then(crashDuringDelivery)
      // 在庫のアウトボックスは 0: 注文 1 の StockReserved、1: 注文 2 の StockReservationFailed
      .then(startDelivery(InventoryOutbox, 1))
      .then(deliverToApplyStockReservation)
      .expect(and {
        ordering.orders.get(2) == ASR::Cancelled({ order: ASR::placedOrder(2), shortProducts: [PO::WidgetCode(1)] }),
        inventory.stock.get(RS::WidgetStockCode(1)) == 1,
      })

  /// 明細のない注文は受け付けないので、OrderPlaced は出ず、在庫の引き当てにも届かない
  run emptyOrderIsNotPlacedTest =
    init
      .then(placeOrder({ ...ORDER_1, lines: [] }))
      .expect(and {
        lastStep == PlaceOrderRejected,
        ordering.orders == Map(),
        ordering.outbox == [],
      })

  /// 送信サービスが受け付けなければ、何も記録せず、OrderPlaced は配信済みにならない。送り直しを待つ間も、ほかの
  /// メッセージは配信する。次の配信で同じ OrderPlaced がもう一度届き、在庫の引き当ては2回目を捨て、確認メールは
  /// 送り直して1回だけ記録する
  run refusedMailIsRetriedUntilSentTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .then(deliverToAcknowledgeOrder(false))
      .then(finishDelivery)
      .expect(and {
        lastStep == LeftPendingForRetry,
        not(ordering.dispatched.contains(0)),
        sentMails == [],
        ordering.acknowledgedOrders == Set(),
      })
      .then(startDelivery(InventoryOutbox, 0))
      .then(deliverToApplyStockReservation)
      .then(finishDelivery)
      .expect(and {
        ordering.orders.get(1) == ASR::Confirmed(ASR::placedOrder(1)),
        inventory.dispatched == Set(0),
      })
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .expect(lastStep == DuplicateOrderPlacedDropped)
      .then(deliverToAcknowledgeOrder(true))
      .then(recordAcknowledgment({ orderId: 1 }))
      .then(finishDelivery)
      .expect(and {
        lastStep == MarkedDispatched,
        ordering.dispatched.contains(0),
        sentMails == [1],
        ordering.acknowledgedOrders == Set(1),
        countAcknowledgmentEvents(ordering.outbox, 1) == 1,
        inventory.stock.get(RS::WidgetStockCode(1)) == 1,
      })

  /// 取り消した注文にも、確認メールを送る
  run cancelledOrderStillGetsMailTest =
    init
      // W3 は在庫に記録がない。請求額が0なので、アウトボックスは 0: OrderPlaced だけ
      .then(placeOrder({ ...ORDER_1, lines: [widgetLine(3, 1)] }))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToReserveStock)
      .then(crashDuringDelivery)
      .then(startDelivery(InventoryOutbox, 0))
      .then(deliverToApplyStockReservation)
      .then(finishDelivery)
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToAcknowledgeOrder(true))
      .expect(and {
        isCancelled(ordering.orders.get(1)),
        sentMails == [1],
      })

  /// 同じ OrderPlaced がもう一度届いても、送ったことの記録を見て、確認メールの2回目は送らない
  run redeliveredOrderPlacedSendsNoSecondMailTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToAcknowledgeOrder(true))
      .then(recordAcknowledgment({ orderId: 1 }))
      .then(crashDuringDelivery)
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToAcknowledgeOrder(true))
      .expect(and {
        lastStep == AcknowledgeOrderRan(AO::Ok(AO::AlreadyAcknowledged)),
        sentMails == [1],
      })

  /// 送信と記録の間で落ちると、送ったことが記録されないので、もう一度届いたときに確認メールが2回送られる
  /// （acknowledge-order.md の「決めたこと」にある危険。記録は1つだけ残る）
  run crashBetweenSendAndRecordSendsSecondMailTest =
    init
      .then(placeOrder(ORDER_1))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToAcknowledgeOrder(true))
      .then(crashBetweenSendAndRecord({ orderId: 1 }))
      .then(startDelivery(OrderingOutbox, 0))
      .then(deliverToAcknowledgeOrder(true))
      .then(recordAcknowledgment({ orderId: 1 }))
      .expect(and {
        sentMails == [1, 1],
        crashesAfterSend.get(1) == 1,
        ordering.acknowledgedOrders == Set(1),
        countAcknowledgmentEvents(ordering.outbox, 1) == 1,
      })
}
