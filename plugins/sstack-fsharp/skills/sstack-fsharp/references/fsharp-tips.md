# F# でつまずきやすい点

## レコードのフィールド名の衝突

sstack ではフィールド名が同じレコードがたくさんできる（`UnvalidatedOrder.OrderId: string` と `PricedOrder.OrderId: OrderId` など）。F# はフィールド名からレコードの型を推論するので、後に宣言された型が選ばれてコンパイルエラーになりやすい。

レコードを作るときは、型名で修飾するか型注釈を付ける。

```fsharp
// 型名で修飾する
{ PricedOrder.OrderId = orderId; CustomerInfo = customerInfo; ... }

// 型注釈を付ける
let event: OrderAcknowledgmentSent = { OrderId = orderId; EmailAddress = email }
```

フィールドを読むときは、引数に型注釈を付けておけば迷わない：`let toX (line: UnvalidatedOrderLine) = ...`

## コンパイル順

F# はプロジェクトファイルに書いた順にコンパイルされ、後のファイルしか前のファイルを参照できない。

```xml
<Compile Include="Common/SimpleTypes.fs" />
<Compile Include="Common/CompoundTypes.fs" />
<Compile Include="PlaceOrder/PublicTypes.fs" />
<Compile Include="PlaceOrder/InternalTypes.fs" />
<Compile Include="PlaceOrder/Implementation.fs" />
```

新しいファイルを足したら、必ず `.fsproj` の正しい位置に `<Compile Include>` を追加する。

## private な単一ケース共用体

```fsharp
type OrderId = private OrderId of string

module OrderId =
    let value (OrderId s) = s
    let create fieldName input = ConstrainedType.createString fieldName OrderId 50 input
```

- ケースのコンストラクタは型と同じファイルの中でしか使えないので、`create` と `value` は同じファイルの同名モジュールに置く。
- 他のファイルでは `OrderId.value x` で中身を取り出す（パターンマッチ `(OrderId s)` はできない）。

## FsToolkit.ErrorHandling

```fsharp
open FsToolkit.ErrorHandling

// 同期の Result
result {
    let! a = createA ...        // Result<A, E>
    let! b = createB ...        // Result<B, E>
    return { X.A = a; B = b }
}

// 非同期の Result
asyncResult {
    let! a = createA ...                             // Result<A, E> も束縛できる
    let! b = fetchB ... |> AsyncResult.mapError f    // Async<Result<B, E>>
    let! c = sendC ... |> Async.map Ok               // Async<C>（失敗しない非同期処理）
    return ...
}

// リストの各要素を検証（最初のエラーで止まる）
lines |> List.traverseResultM validateLine

// すべてのエラーを集める
validation {
    let! name = validateName input.Name
    and! email = validateEmail input.Email
    return { Name = name; Email = email }
}
```

- 一つのコンピュテーション式の中ではエラー型をそろえる。違う場合は `Result.mapError` / `AsyncResult.mapError` で変換してから束縛する。
- バージョンによって API が少し違うので、使っているバージョンのドキュメントを確認する。
