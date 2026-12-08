# 在庫を引き当てる（ReserveStock）

- コンテキスト: 在庫
- 種類: コマンドのワークフロー
- 起動: OrderPlaced（注文コンテキストのイベント。腐敗防止層で在庫の言葉に変換してから渡す）
- 操作する人と権限: なし（システムが動かす）
- 形式仕様: [reserve-stock.qnt](reserve-stock.qnt)（状態の遷移と守る性質。Quint で検査する）

## 流れ

```
workflow "在庫を引き当てる" =
    入力: 引き当てのコマンド（ReserveStockCommand。注文 ID AND 明細のリスト）
    出力（成功）: 引き当てた（StockReserved）OR 在庫が足りなかった（StockReservationFailed）
    出力（失敗）: 検証エラー（ValidationError）
    保存: 引き当て後の在庫数と、出力のイベント（まとめて。SaveStockReservation）

    // ステップ1
    コマンドを検証する（注文 ID、明細ごとの製品コードと数量）
    検証エラーなら: 検証エラーで終わる（何も保存しない）

    // ステップ2
    製品ごとに、必要な数量を合計する

    // ステップ3
    製品ごとに、今の在庫数を読み込む（GetAvailableStock）

    // ステップ4
    判断する:
        足りない製品が1つもなければ: 引き当てる（引き当て後の在庫数 = 今の在庫数 − 必要な数量）
        1つでも足りなければ: 1つも引き当てない（業務ルール: 一部だけの引き当てはしない）

    // ステップ5
    引き当て後の在庫数とイベントを保存する（SaveStockReservation。足りなかったときはイベントだけ）
```

## データ

```
data 在庫の製品コード（StockProductCode） = W + 数字4桁 OR G + 数字3桁（注文の製品コードとは別の型。意図的な重複）
data 在庫の数量（StockQuantity） = 0〜1000000
data 在庫数（StockLevel） = 在庫の製品コード AND 在庫の数量
data 引き当てた（StockReserved） = 注文 AND 引き当てた明細のリスト
data 在庫が足りなかった（StockReservationFailed） = 注文 AND 足りなかった製品のリスト
```

## イベントのつながり

- 前: OrderPlaced ← 注文を受け付ける（注文）
- 後: StockReserved / StockReservationFailed → 在庫の引き当て結果を反映する（注文）

## 決めたこと

- 在庫が足りないのはエラーではなく業務上の結果なので、イベント（StockReservationFailed）として返す（ルール15）。
- 読み込みから保存までと、処理済みのメッセージの記録を1つのトランザクションに入れる。同じ OrderPlaced が2回届いても、2回は引き当てない。
