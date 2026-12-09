# 注文を受け付ける（PlaceOrder）

- コンテキスト: 注文
- 種類: コマンドのワークフロー
- 起動: `POST /orders`
- 操作する人と権限: 誰でも（お手本では業務上の権限の判定はない）
- 形式仕様: [place-order.qnt](place-order.qnt)（状態の遷移と守る性質。Quint で検査する）

## 流れ

```
workflow "注文を受け付ける" =
    入力: 未検証の注文（UnvalidatedOrder）
    出力（成功）: OrderPlaced
                AND BillableOrderPlaced（請求額が0より大きいときだけ）
    出力（失敗）: 検証エラー（ValidationError）OR 価格計算エラー（PricingError）
    保存: 引き当て待ちの注文（PendingStock）と、出力のイベント（まとめて。SavePlacedOrder）

    // ステップ1
    do 注文を検証する（ValidateOrder）
    検証エラーなら: 検証エラーで終わる（何も保存しない）

    // ステップ2
    do 価格を計算する（PriceOrder）
    価格計算エラーなら: 価格計算エラーで終わる（何も保存しない）

    // ステップ3
    do イベントを作る（CreateEvents）

    // ステップ4
    引き当て待ちの注文として、イベントと一緒に保存する（SavePlacedOrder）
```

## ステップ

```
substep "注文を検証する（ValidateOrder）" =
    入力: 未検証の注文（UnvalidatedOrder）
    出力: 検証済みの注文（ValidatedOrder）OR 検証エラー（ValidationError）
    依存: 製品コードがあるか（CheckProductCodeExists。カタログの「注文できる製品」）
          住所が実在するか（CheckAddressExists。住所確認サービス）

    注文 ID、顧客の名前とメールアドレスを検証する
    配送先と請求先の住所が実在するかを確かめ、形式を検証する
    明細が1つ以上あるかを確かめる
    明細ごとに:
        製品コードの形式を検証し、注文できる製品かを確かめる
        製品の種類に合わせて数量を検証する（ウィジェットは個数、ギズモは重さ）
    すべて正しければ: 検証済みの注文を返す
    そうでなければ: 最初の検証エラーを返す

substep "価格を計算する（PriceOrder）" =
    入力: 検証済みの注文（ValidatedOrder）
    出力: 価格計算済みの注文（PricedOrder）OR 価格計算エラー（PricingError）
    依存: 製品の価格（GetProductPrice。カタログ）

    明細ごとに: 明細金額 = 単価 × 数量（上限を超えたら価格計算エラー）
    請求額 = 明細金額の合計（上限を超えたら価格計算エラー）

substep "イベントを作る（CreateEvents）" =
    入力: 価格計算済みの注文（PricedOrder）
    出力: イベントのリスト

    OrderPlaced を作る
    請求額が0より大きければ: BillableOrderPlaced も作る
```

## データ

```
data 未検証の注文（UnvalidatedOrder） =
    注文 ID AND 顧客情報 AND 配送先住所 AND 請求先住所 AND 明細のリスト（すべて文字列・数値のまま）

data 顧客情報（CustomerInfo） = 名前（姓 AND 名。各50文字以内） AND メールアドレス（@ を含む）
data 住所（Address） = 住所1（50文字以内） AND 住所2（任意） AND 市区町村 AND 郵便番号（123-4567 または 1234567）

data 製品コード（ProductCode） = ウィジェットのコード（W + 数字4桁） OR ギズモのコード（G + 数字3桁）
data 注文の数量（OrderQuantity） = 個数（ウィジェット。1〜1000 の整数） OR 重さ（ギズモ。0.05〜100 kg）

data 価格（Price） = 0〜1000
data 請求額（BillingAmount） = 0〜10000

data 検証済みの注文（ValidatedOrder） =
    注文 ID AND 顧客情報 AND 配送先住所 AND 請求先住所 AND 検証済みの明細のリスト（1つ以上）

data 価格計算済みの注文（PricedOrder） =
    注文 ID AND 顧客情報 AND 配送先住所 AND 請求先住所 AND 請求額 AND 価格計算済みの明細のリスト（1つ以上）
```

状態の流れ: 未検証の注文 → 検証済みの注文 → 価格計算済みの注文 → 引き当て待ち（PendingStock）として保存

## イベントのつながり

- 前: なし（HTTP から）
- 後: OrderPlaced → 在庫を引き当てる（在庫）、確認メールを送る（注文）
      BillableOrderPlaced → 請求（このお手本にはない）

## 決めたこと

- 確認メールはこのワークフローでは送らない。メール送信は注文の保存と同じトランザクションに入れられないので、OrderPlaced を受けて動く「確認メールを送る」に分けた（本の PlaceOrder では最後のステップ）。
- 在庫は別のコンテキストが引き当てるので、受け付けた注文は「引き当て待ち」から始まる（ルール15）。
- 明細が1つもない注文は、検証エラーにする。受け付けると、OrderPlaced を受けた在庫の引き当て（ReserveStock）が検証エラーになり、注文が引き当て待ちのまま残る（event-flow.qnt の検査で見つけた）。
