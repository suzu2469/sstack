# ワークフローの一覧とつながり

このお手本のワークフローの文書です。コードを読む前に、ここから読みます。
書き方は、dmmf スキルの `references/workflow-document.md` にあります（『Domain Modeling Made Functional』の、型を書く前にワークフローを文章で書く方法に沿っています）。

| ワークフロー | コンテキスト | 種類 | 起動 | 文書 |
|---|---|---|---|---|
| 注文を受け付ける（PlaceOrder） | 注文 | コマンド | `POST /orders` | [place-order.md](place-order.md) |
| 確認メールを送る（AcknowledgeOrder） | 注文 | コマンド | OrderPlaced | [acknowledge-order.md](acknowledge-order.md) |
| 在庫を引き当てる（ReserveStock） | 在庫 | コマンド | OrderPlaced | [reserve-stock.md](reserve-stock.md) |
| 在庫の引き当て結果を反映する（ApplyStockReservation） | 注文 | コマンド | StockReserved / StockReservationFailed | [apply-stock-reservation.md](apply-stock-reservation.md) |
| 製品を登録する（RegisterProduct） | カタログ | コマンド | `POST /products` | [register-product.md](register-product.md) |
| 見積もる（QuotePrice） | カタログ | クエリ | `POST /products/quote` | [quote-price.md](quote-price.md) |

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
