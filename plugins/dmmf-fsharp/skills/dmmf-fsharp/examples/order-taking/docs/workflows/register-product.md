# 製品を登録する（RegisterProduct）

- コンテキスト: カタログ
- 種類: コマンドのワークフロー
- 起動: `POST /products`
- 操作する人と権限: カタログ管理者だけ（業務上の権限なので、ワークフローの最初のステップで判定する）
- 形式仕様: [register-product.qnt](register-product.qnt)（状態の遷移と守る性質。Quint で検査する）

## 流れ

```
workflow "製品を登録する" =
    入力: 操作する人（Actor） AND 未検証の製品（UnvalidatedProduct）
    出力（成功）: 製品を登録した（ProductRegistered）
    出力（失敗）: 権限がない（NotAuthorized）OR 検証エラー（ValidationError）OR 登録済みの製品コード（DuplicateProductCode）
    保存: 製品（SaveProduct）

    // ステップ1
    権限を確かめる（ProductAccessPolicy.canManageProducts）
    カタログ管理者でなければ: 権限がないで終わる

    // ステップ2
    製品を検証する
    検証エラーなら: 検証エラーで終わる

    // ステップ3
    製品コードが登録済みでないかを確かめる（ProductCodeExists）
    登録済みなら: 登録済みの製品コードで終わる

    // ステップ4
    製品を保存する（SaveProduct）
```

## データ

```
data 操作する人（Actor） = 匿名 OR 顧客（ユーザー ID） OR カタログ管理者（ユーザー ID）
data 製品（Product） = 製品コード AND 製品名（100文字以内） AND 単価（0〜1000） AND 公開範囲
data 製品コード（CatalogProductCode） = W + 数字4桁 OR G + 数字3桁
data 公開範囲（ProductVisibility） = 公開中（Published）OR 非公開（Hidden）
```

## イベントのつながり

- 前: なし（HTTP から）
- 後: ProductRegistered → 検索インデックスの更新など（このお手本にはない）

## 決めたこと

- 「入力を検証して保存するだけ」の CRUD に見えたが、権限の確認・重複の確認・登録したことを知らせるイベントがあるので、ワークフローにした（ルール11）。
