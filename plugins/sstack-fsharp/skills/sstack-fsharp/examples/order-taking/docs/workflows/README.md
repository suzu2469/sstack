# ワークフローの一覧とつながり

このお手本のワークフローの文書と形式仕様です。コードを読む前に、ここから読みます。
文書の書き方は sstack スキルの `references/workflow-document.md`（『Domain Modeling Made Functional』の、型を書く前にワークフローを文章で書く方法）、形式仕様（Quint）の書き方は `references/formal-spec.md` にあります。文書は流れを、形式仕様は状態の遷移と守る性質を書き、型や実装より先に両方を書いて開発者と合意します。

| ワークフロー | コンテキスト | 種類 | 起動 | 文書 | 形式仕様 |
|---|---|---|---|---|---|
| 注文を受け付ける（PlaceOrder） | 注文 | コマンド | `POST /orders` | [place-order.md](place-order.md) | [place-order.qnt](place-order.qnt) |
| 確認メールを送る（AcknowledgeOrder） | 注文 | コマンド | OrderPlaced | [acknowledge-order.md](acknowledge-order.md) | [acknowledge-order.qnt](acknowledge-order.qnt) |
| 在庫を引き当てる（ReserveStock） | 在庫 | コマンド | OrderPlaced | [reserve-stock.md](reserve-stock.md) | [reserve-stock.qnt](reserve-stock.qnt) |
| 在庫の引き当て結果を反映する（ApplyStockReservation） | 注文 | コマンド | StockReserved / StockReservationFailed | [apply-stock-reservation.md](apply-stock-reservation.md) | [apply-stock-reservation.qnt](apply-stock-reservation.qnt) |
| 製品を登録する（RegisterProduct） | カタログ | コマンド | `POST /products` | [register-product.md](register-product.md) | [register-product.qnt](register-product.qnt) |
| 見積もる（QuotePrice） | カタログ | クエリ | `POST /products/quote` | [quote-price.md](quote-price.md) | [quote-price.qnt](quote-price.qnt) |

製品一覧・製品の詳細（`GET /products`、`GET /products/{code}`）は、見てよいものを絞り込んで返すだけの薄いクエリなので、ワークフローの文書は作っていない（ルール11）。

## イベントのつながり

```mermaid
flowchart LR
  HTTP1["POST /orders"] --> PlaceOrder["注文を受け付ける<br/>（注文）"]
  PlaceOrder -- OrderPlaced --> ReserveStock["在庫を引き当てる<br/>（在庫）"]
  PlaceOrder -- OrderPlaced --> AcknowledgeOrder["確認メールを送る<br/>（注文）"]
  PlaceOrder -- BillableOrderPlaced --> Billing["請求（このお手本にはない）"]
  ReserveStock -- "StockReserved /<br/>StockReservationFailed" --> Apply["在庫の引き当て結果を反映する<br/>（注文）"]
  Apply -- "OrderConfirmed /<br/>OrderCancelled" --> Others["他のコンテキスト（このお手本にはない）"]
  AcknowledgeOrder -- OrderAcknowledgmentSent --> Others
```

矢印のイベントは、送る側が状態の保存と同じトランザクションでアウトボックスに記録し、コミットの後に受け取る側へ届く（ルール15）。

イベントのつながりの形式仕様は [event-flow.qnt](event-flow.qnt) です。4つのワークフローの仕様の判断を読み込み、アウトボックスの配信が同じイベントをもう一度届けても受け取る側が処理済みの記録で捨てること、在庫が負にならないこと、受け付けた注文が引き当て待ちのまま残らないこと、送信サービスが受け付けなかった確認メールは OrderPlaced を配信済みにせずに送り直すこと、確認メールは送信と記録の間で落ちたときだけ2回送られうることを確かめています。

## 形式仕様の検査

各 `.qnt` の先頭のコメントに、検査のコマンドがあります。このフォルダーで実行します（Node.js が要ります）。

```
npx @informalsystems/quint@0.35.0 test place-order.qnt
npx @informalsystems/quint@0.35.0 run place-order.qnt --max-steps=5 --max-samples=3000
```
