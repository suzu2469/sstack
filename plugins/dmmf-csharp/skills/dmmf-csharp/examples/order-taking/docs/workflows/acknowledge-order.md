# 確認メールを送る（AcknowledgeOrder）

- コンテキスト: 注文
- 種類: コマンドのワークフロー
- 起動: OrderPlaced（自分のコンテキストのイベント。コミットの後にアウトボックスから届く）
- 操作する人と権限: なし（システムが動かす）
- 形式仕様: [acknowledge-order.qnt](acknowledge-order.qnt)（状態の遷移と守る性質。Quint で検査する）

## 流れ

```
workflow "確認メールを送る" =
    入力: 注文 ID（AcknowledgeOrderCommand）
    出力（成功）: 送った（OrderAcknowledgmentSent）
                OR すでに送ってあった（AlreadyAcknowledged）
                OR 送信サービスが受け付けなかった（NotSent）
    出力（失敗）: 注文が見つからない（OrderNotFound）
    保存: 送ったことの記録と、OrderAcknowledgmentSent（まとめて。SaveAcknowledgment）

    // ステップ1
    注文を読み込む（FindOrder）
    見つからなければ: 注文が見つからないで終わる

    // ステップ2
    この注文に送ったかを確かめる（WasAcknowledged）
    送ってあれば: すでに送ってあったで終わる（業務ルール: 確認メールは注文ごとに1回だけ）

    // ステップ3
    確認メールの文面を作り（CreateOrderAcknowledgmentLetter）、送る（SendOrderAcknowledgment）
    送信サービスが受け付けなければ: 送信サービスが受け付けなかったで終わる（注文の失敗にはしない。何も保存しない。
        OrderPlaced は配信済みにならず、次の配信でもう一度届いて送り直す）

    // ステップ4
    送ったことを保存する（SaveAcknowledgment）
```

## データ

```
data 確認メール（OrderAcknowledgment） = 宛先のメールアドレス AND 文面（HTML）
data 送った（OrderAcknowledgmentSent） = 注文 ID AND メールアドレス
```

注文の状態（引き当て待ち・確定・取り消し）のどれでも、受け付けた注文の確認メールは送る。

## イベントのつながり

- 前: OrderPlaced ← 注文を受け付ける
- 後: OrderAcknowledgmentSent → 他のコンテキスト（このお手本にはない）

## 決めたこと

- 外部への副作用（メール送信）を含むので、このワークフローはトランザクションで包まない。受け取る側も、メッセージを処理済みとして記録する仕組みは使わない。
- 2回目の送信は「この注文に送ったか」の記録で防ぐ。送信と記録の間で落ちれば2回送られうる。気になるなら、送信サービスの冪等キー（注文 ID）を使う。
- 送信サービスが受け付けなかったとき（NotSent）は、何も保存せず、受け取るハンドラーが「あとで送り直す」と答える。アウトボックスの配信は、受け取るハンドラーがすべて処理し終えたメッセージだけを配信済みにするので、OrderPlaced は配信済みにならず、次の配信でもう一度届く。送信サービスが受け付けるまで送り直す（このお手本では、回数の上限を決めていない）。送り直しを待つメッセージがあっても、ほかのメッセージの配信は止めない。
- もう一度届いた OrderPlaced は、在庫を引き当てる（ReserveStock）にも届くが、そちらは処理済みのメッセージの記録で2回目を捨てる。
- 本番では、送り直す回数の上限と間隔を決め、上限を超えたメッセージはデッドレターに移して調べる。
