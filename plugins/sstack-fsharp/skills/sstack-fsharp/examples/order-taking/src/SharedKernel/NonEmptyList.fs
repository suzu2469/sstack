namespace SharedKernel

// 共有カーネル（ルール13）: 1つ以上の要素を持つリスト。
// ルール3: 「明細は1つ以上」のような、空であってはならない集まりを型で表す（空のリストを作れないので、空の場合を考えなくてよい）。
// 注文の受付（PlaceOrder）、在庫の引き当て（ReserveStock）、見積もり（QuotePrice）の3つで使うので、ここに置く。

/// 1つ以上の要素を持つ、不変のリスト。作れるのは NonEmptyList モジュールの関数だけ
type NonEmptyList<'a> = private { Head: 'a; Tail: 'a list }

module NonEmptyList =

    /// 先頭の要素と残りの要素から作る（必ず1つ以上になる）
    let create (head: 'a) (tail: 'a list) : NonEmptyList<'a> = { Head = head; Tail = tail }

    /// 1つ以上あれば Some、空なら None。空のときにどのエラーにするかは、呼び出す側（ワークフロー）が決める
    let ofList (items: 'a list) : NonEmptyList<'a> option =
        match items with
        | head :: tail -> Some(create head tail)
        | [] -> None

    let toList (list: NonEmptyList<'a>) : 'a list = list.Head :: list.Tail

    /// 各要素に f を適用する（要素の数は変わらないので、1つ以上のまま）
    let map (f: 'a -> 'b) (list: NonEmptyList<'a>) : NonEmptyList<'b> =
        create (f list.Head) (List.map f list.Tail)

    /// 各要素に f を適用し、すべて成功なら同じ数の要素の NonEmptyList を、失敗があれば最初のエラーを返す
    /// （最初のエラーの後の要素には f を適用しない。FsToolkit の List.traverseResultM と同じ）
    let traverseResultM (f: 'a -> Result<'b, 'e>) (list: NonEmptyList<'a>) : Result<NonEmptyList<'b>, 'e> =
        let addTo (results: Result<'b list, 'e>) (item: 'a) =
            match results with
            | Ok reversed -> f item |> Result.map (fun value -> value :: reversed)
            | Error error -> Error error

        match f list.Head with
        | Ok head -> list.Tail |> List.fold addTo (Ok []) |> Result.map (fun reversed -> create head (List.rev reversed))
        | Error error -> Error error
