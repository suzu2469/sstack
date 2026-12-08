# 在庫の引き当て結果を反映する（ApplyStockReservation）

- コンテキスト: 注文
- 種類: コマンドのワークフロー
- 起動: StockReserved / StockReservationFailed（在庫コンテキストのイベント。腐敗防止層で注文の言葉に変換してから渡す）
- 操作する人と権限: なし（システムが動かす）
- 形式仕様: [apply-stock-reservation.qnt](apply-stock-reservation.qnt)（状態の遷移と守る性質。Quint で検査する）

## 流れ

```
workflow "在庫の引き当て結果を反映する" =
    入力: 引き当ての結果（StockReservationOutcome）
          = 引き当てられた（StockWasReserved）OR 足りなかった（StockWasShort。足りなかった製品のリスト）
    出力（成功）: 注文を確定した（OrderConfirmed）OR 注文を取り消した（OrderCancelled）
    出力（失敗）: 注文が見つからない（OrderNotFound）OR すでに確定・取り消し済み（OrderAlreadyResolved）
    保存: 注文の新しい状態と、出力のイベント（まとめて。SaveResolvedOrder）

    // ステップ1
    注文を読み込む（FindOrder）
    見つからなければ: 注文が見つからないで終わる

    // ステップ2
    判断する（業務ルール: 引き当て待ちの注文だけが、確定か取り消しに進める）:
        引き当て待ち AND 引き当てられた: 確定（Confirmed）にする
        引き当て待ち AND 足りなかった: 取り消し（Cancelled）にする
        確定・取り消し済み: すでに確定・取り消し済みで終わる（何も保存しない）

    // ステップ3
    新しい状態とイベントを保存する（SaveResolvedOrder）
```

## データ

```
data 注文の状態（OrderState） =
    引き当て待ち（PendingStock）
    OR 確定（Confirmed）
    OR 取り消し（Cancelled。足りなかった製品のリストを持つ）
```

状態の流れ: 引き当て待ち → 確定 OR 取り消し

## イベントのつながり

- 前: StockReserved / StockReservationFailed ← 在庫を引き当てる（在庫）
- 後: OrderConfirmed / OrderCancelled → 他のコンテキスト（このお手本にはない）

## 決めたこと

- ドメインのエラー（すでに確定済みなど）は、もう一度配信しても結果が変わらないので、受け取るハンドラーは処理済みにして記録だけ残す。
- 読み込みから保存までと、処理済みのメッセージの記録を1つのトランザクションに入れる。
