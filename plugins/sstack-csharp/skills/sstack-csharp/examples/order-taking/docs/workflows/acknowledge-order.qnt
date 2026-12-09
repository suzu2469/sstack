// 確認メールを送る（AcknowledgeOrder）の形式仕様
//
// 流れの説明は acknowledge-order.md。型・ステップ・イベントの名前は、文書の括弧の中と実装の型にそろえる。
// 検査（このフォルダーで実行する）:
//   quint typecheck acknowledge-order.qnt
//   quint test acknowledge-order.qnt
//   quint run acknowledge-order.qnt --max-steps=5 --max-samples=3000
//
// 仕様に書いたこと / 書かなかったこと:
// - 注文の状態（引き当て待ち・確定・取り消し）のどれでも送るので、FindOrder は状態を区別せず、受け付けた注文
//   （place-order.qnt の PricedOrder）を返すものとして書く。どの状態でも送ることは event-flow.qnt で確かめる。
//   quint test は import した place-order.qnt のシナリオも一緒に流す。
// - 確認メールの宛先と文面（CreateOrderAcknowledgmentLetter の HTML）は書かない。place-order.qnt の PricedOrder は
//   顧客情報を持たないので、送った（OrderAcknowledgmentSent）も注文 ID だけで表す（メールアドレスは書かない）。
// - 送信サービスが受け付けたメールは「外の世界」の var（sentMails）に記録する。実装の状態ではない。
// - このワークフローはトランザクションで包まない（メール送信は取り消せない）。この仕様では1回の実行を1つの遷移で
//   書いた。送信と記録の間で落ちる場合（2回送られうる）は event-flow.qnt に書いた。
// - 送信サービスが受け付けなかった（NotSent）ときに送り直すのは、受け取るハンドラーとアウトボックスの配信
//   （OrderPlaced を配信済みにしない）。それも event-flow.qnt に書いた。この仕様では、NotSent なら何も保存しない
//   ことと、送り直したときに、まだ送っていなければ送ることだけを書く。
module acknowledgeOrder {

  import placeOrder as PO from "./place-order"

  type Result[ok, err] = Ok(ok) | Err(err)

  // =====================================================================
  // データ（data）
  // =====================================================================

  type OrderId = int

  /// 入力: 注文 ID（AcknowledgeOrderCommand）
  type AcknowledgeOrderCommand = { orderId: OrderId }

  /// 送った（OrderAcknowledgmentSent）= 注文 ID（メールアドレスは、この仕様では書かない）
  type OrderAcknowledgmentSent = { orderId: OrderId }

  /// 出力（成功）: 送った（AcknowledgmentSent）OR すでに送ってあった（AlreadyAcknowledged）
  /// OR 送信サービスが受け付けなかった（NotSent）
  type AcknowledgeOrderResult =
    | AcknowledgmentSent(OrderAcknowledgmentSent)
    | AlreadyAcknowledged
    | NotSent

  /// 失敗: 注文が見つからない（OrderNotFound）。失敗はこれだけなので、和型ではなく、見つからなかった注文 ID で表す
  type OrderNotFound = { orderId: OrderId }
  type AcknowledgeOrderError = OrderNotFound

  // =====================================================================
  // 依存（I/O）。ワークフローの外の世界が答える
  // =====================================================================

  type Dependencies = {
    // 受け付けた注文（FindOrder。注文コンテキストの DB。状態は問わない）
    orders: OrderId -> PO::PricedOrder,
    // 確認メールを送った注文（WasAcknowledged。送ったことの記録）
    acknowledgedOrders: Set[OrderId],
    // 送信サービスが受け付けるか（SendOrderAcknowledgment の答え。Sent なら true、NotSent なら false）
    mailServiceAccepts: bool,
  }

  // =====================================================================
  // ステップ（substep）。文書と同じ順番
  // =====================================================================

  /// ステップ1: 注文を読み込む（FindOrder）。見つからなければ、注文が見つからない（OrderNotFound）
  pure def findOrder(deps: Dependencies, orderId: OrderId): Result[PO::PricedOrder, AcknowledgeOrderError] =
    if (deps.orders.keys().contains(orderId)) Ok(deps.orders.get(orderId)) else Err({ orderId: orderId })

  /// ステップ2: この注文に送ったかを確かめる（WasAcknowledged）
  pure def wasAcknowledged(deps: Dependencies, orderId: OrderId): bool =
    deps.acknowledgedOrders.contains(orderId)

  /// ステップ3: 確認メールの文面を作り（CreateOrderAcknowledgmentLetter）、送る（SendOrderAcknowledgment）。
  /// 送信サービスが受け付けたかを返す（文面の中身は書かない）
  pure def sendOrderAcknowledgment(deps: Dependencies, order: PO::PricedOrder): bool =
    deps.mailServiceAccepts

  /// 確認メールを送る（AcknowledgeOrder）: 注文を読み込む → 送ったかを確かめる → 送る。
  /// 送れたら、保存するもの（OrderAcknowledgmentSent）を返す
  pure def acknowledgeOrder(deps: Dependencies, command: AcknowledgeOrderCommand): Result[AcknowledgeOrderResult, AcknowledgeOrderError] =
    match findOrder(deps, command.orderId) {
      | Err(error) => Err(error)
      | Ok(order) =>
        // 業務ルール: 確認メールは注文ごとに1回だけ
        if (wasAcknowledged(deps, command.orderId)) Ok(AlreadyAcknowledged)
        // 送信サービスが受け付けなければ NotSent で終わる（注文の失敗にはしない）
        else if (sendOrderAcknowledgment(deps, order)) Ok(AcknowledgmentSent({ orderId: order.orderId }))
        else Ok(NotSent)
    }

  // =====================================================================
  // 保存される状態（SaveAcknowledgment が、送ったことの記録とイベントをまとめて書き込む）
  // =====================================================================

  /// 確認メールを送った注文（送ったことの記録）
  var acknowledgedOrders: Set[OrderId]
  /// アウトボックス（他のコンテキストに知らせるイベント）
  var outbox: List[OrderAcknowledgmentSent]
  /// 外の世界: 送信サービスが受け付けた確認メール（宛先の注文 ID）。実装の状態ではない
  var sentMails: List[OrderId]

  // 検査のための記録（実装にはない）: 直前の実行の結果と、実行する前の状態
  type LastRun = NotRunYet | Finished(AcknowledgeOrderResult) | Rejected(AcknowledgeOrderError)
  var lastRun: LastRun
  var acknowledgedBefore: Set[OrderId]
  var outboxBefore: List[OrderAcknowledgmentSent]
  var sentMailsBefore: List[OrderId]

  /// 受け付けた注文（PlaceOrder が保存したもの）
  pure def placedOrder(orderId: OrderId): PO::PricedOrder = {
    orderId: orderId,
    billingAddress: 1,
    amountToBill: 80000,
    lines: [{ productCode: PO::WidgetCode(1), quantity: PO::Units(2), linePrice: 80000 }],
  }

  /// 検査で使う注文: 1 と 2 は保存されている。3 は保存されていない
  pure val ORDERS: OrderId -> PO::PricedOrder = Map(1 -> placedOrder(1), 2 -> placedOrder(2))

  action init = all {
    acknowledgedOrders' = Set(),
    outbox' = [],
    sentMails' = [],
    lastRun' = NotRunYet,
    acknowledgedBefore' = Set(),
    outboxBefore' = [],
    sentMailsBefore' = [],
  }

  /// 1回の実行。送れたら、メールは外の世界に出て、送ったことの記録と OrderAcknowledgmentSent を
  /// まとめて保存する（SaveAcknowledgment）。すでに送ってあった・受け付けなかった・注文が見つからないなら何もしない
  action runAcknowledgeOrder(mailServiceAccepts: bool, command: AcknowledgeOrderCommand): bool = all {
    acknowledgedBefore' = acknowledgedOrders,
    outboxBefore' = outbox,
    sentMailsBefore' = sentMails,
    val deps = { orders: ORDERS, acknowledgedOrders: acknowledgedOrders, mailServiceAccepts: mailServiceAccepts }
    match acknowledgeOrder(deps, command) {
      | Ok(result) => all {
        lastRun' = Finished(result),
        match result {
          | AcknowledgmentSent(acknowledgment) => all {
            sentMails' = sentMails.append(acknowledgment.orderId),
            acknowledgedOrders' = acknowledgedOrders.union(Set(acknowledgment.orderId)),
            outbox' = outbox.append(acknowledgment),
          }
          | AlreadyAcknowledged => all { sentMails' = sentMails, acknowledgedOrders' = acknowledgedOrders, outbox' = outbox }
          | NotSent => all { sentMails' = sentMails, acknowledgedOrders' = acknowledgedOrders, outbox' = outbox }
        },
      }
      | Err(error) => all {
        lastRun' = Rejected(error),
        sentMails' = sentMails,
        acknowledgedOrders' = acknowledgedOrders,
        outbox' = outbox,
      }
    },
  }

  action step = {
    nondet orderId = Set(1, 2, 3).oneOf()
    nondet mailServiceAccepts = Set(true, false).oneOf()
    runAcknowledgeOrder(mailServiceAccepts, { orderId: orderId })
  }

  // =====================================================================
  // 守る性質（invariant）。業務ルールと「失敗したら何も保存しない」
  // =====================================================================

  pure def countMails(mails: List[OrderId], orderId: OrderId): int =
    mails.select(id => id == orderId).length()

  pure def countAcknowledgments(events: List[OrderAcknowledgmentSent], orderId: OrderId): int =
    events.select(event => event.orderId == orderId).length()

  pure def toSet(ids: List[OrderId]): Set[OrderId] =
    ids.foldl(Set(), (found, id) => found.union(Set(id)))

  /// 何も変えていない（メールも送らず、何も保存していない）
  val nothingChanged: bool = and {
    sentMails == sentMailsBefore,
    acknowledgedOrders == acknowledgedBefore,
    outbox == outboxBefore,
  }

  /// 確認メールは注文ごとに1回だけ送る（業務ルール）
  invariant mailSentAtMostOncePerOrder =
    toSet(sentMails).forall(id => countMails(sentMails, id) <= 1)

  /// 送ったことのイベント（OrderAcknowledgmentSent）は、注文ごとに1つまで
  invariant atMostOneAcknowledgmentPerOrder =
    outbox.foldl(true, (ok, event) => ok and countAcknowledgments(outbox, event.orderId) == 1)

  /// 送ったことの記録がある注文と、確認メールを送った注文は同じ（記録だけ・メールだけにならない）
  invariant recordMatchesSentMails = acknowledgedOrders == toSet(sentMails)

  /// OrderAcknowledgmentSent は、送ったことを記録した注文の分だけ出す
  invariant eventsOnlyForRecordedAcknowledgments =
    outbox.foldl(Set(), (ids, event) => ids.union(Set(event.orderId))) == acknowledgedOrders

  /// 送信サービスが受け付けなかったら（NotSent）、何も記録しない
  invariant nothingRecordedWhenNotSent =
    match lastRun {
      | Finished(result) => match result {
        | NotSent => nothingChanged
        | _ => true
      }
      | _ => true
    }

  /// すでに送ってあれば（AlreadyAcknowledged）、メールを送らず、何も保存しない
  invariant alreadyAcknowledgedSendsNothing =
    match lastRun {
      | Finished(result) => match result {
        | AlreadyAcknowledged => nothingChanged
        | _ => true
      }
      | _ => true
    }

  /// 注文が見つからないなら、メールを送らず、何も保存しない
  invariant failureSavesNothing =
    match lastRun {
      | Rejected(_) => nothingChanged
      | _ => true
    }

  // 検査で一度は通ってほしい結果（quint run が、それぞれに届いた実行の数を数える）
  observation sent = match lastRun {
    | Finished(result) => match result {
      | AcknowledgmentSent(_) => true
      | _ => false
    }
    | _ => false
  }
  observation alreadyAcknowledged = lastRun == Finished(AlreadyAcknowledged)
  observation notSent = lastRun == Finished(NotSent)
  observation rejectedOrderNotFound = match lastRun {
    | Rejected(_) => true
    | _ => false
  }

  // =====================================================================
  // シナリオ（run）。文書の成功と失敗ごとに1つ。同じ場合を単体テストにも書く
  // =====================================================================

  /// 受け付けた注文に確認メールを送り、送ったことと OrderAcknowledgmentSent を保存する
  run placedOrderGetsMailTest =
    init
      .then(runAcknowledgeOrder(true, { orderId: 1 }))
      .expect(and {
        lastRun == Finished(AcknowledgmentSent({ orderId: 1 })),
        sentMails == [1],
        acknowledgedOrders == Set(1),
        outbox == [{ orderId: 1 }],
      })

  /// すでに送ってあれば、もう一度は送らない
  run alreadyAcknowledgedOrderGetsNoSecondMailTest =
    init
      .then(runAcknowledgeOrder(true, { orderId: 1 }))
      .then(runAcknowledgeOrder(true, { orderId: 1 }))
      .expect(and {
        lastRun == Finished(AlreadyAcknowledged),
        sentMails == [1],
        outbox == [{ orderId: 1 }],
      })

  /// 送信サービスが受け付けなければ NotSent で、送ったことは保存しない。送り直して受け付けられたら、そこで送って記録する
  run refusedMailRecordsNothingTest =
    init
      .then(runAcknowledgeOrder(false, { orderId: 1 }))
      .expect(and {
        lastRun == Finished(NotSent),
        sentMails == [],
        acknowledgedOrders == Set(),
        outbox == [],
      })
      .then(runAcknowledgeOrder(true, { orderId: 1 }))
      .expect(and {
        lastRun == Finished(AcknowledgmentSent({ orderId: 1 })),
        sentMails == [1],
        outbox == [{ orderId: 1 }],
      })

  /// 注文が見つからなければ OrderNotFound で、メールは送らない
  run unknownOrderIsNotFoundTest =
    init
      .then(runAcknowledgeOrder(true, { orderId: 3 }))
      .expect(and { lastRun == Rejected({ orderId: 3 }), sentMails == [], outbox == [] })
}
