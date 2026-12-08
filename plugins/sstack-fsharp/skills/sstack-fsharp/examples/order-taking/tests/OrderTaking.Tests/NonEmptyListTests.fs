module OrderTaking.Tests.NonEmptyListTests

open Xunit
open SharedKernel

// 共有カーネルの NonEmptyList（ルール3: 1つ以上の要素を持つリスト）のテスト

[<Fact>]
let ``空のリストからは作れない`` () =
    Assert.True(NonEmptyList.ofList ([]: int list) |> Option.isNone)

[<Fact>]
let ``1つ以上あれば作れて_順番はそのまま`` () =
    match NonEmptyList.ofList [ 1; 2; 3 ] with
    | Some list -> Assert.Equal<int list>([ 1; 2; 3 ], NonEmptyList.toList list)
    | None -> failwith "作れるはずでした"

[<Fact>]
let ``mapは要素の数と順番を変えない`` () =
    let doubled = NonEmptyList.create 1 [ 2; 3 ] |> NonEmptyList.map (fun x -> x * 2)
    Assert.Equal<int list>([ 2; 4; 6 ], NonEmptyList.toList doubled)

[<Fact>]
let ``traverseResultMはすべて成功なら同じ順番で返す`` () =
    match NonEmptyList.create "1" [ "2"; "3" ] |> NonEmptyList.traverseResultM (fun text -> Ok(int text)) with
    | Ok numbers -> Assert.Equal<int list>([ 1; 2; 3 ], NonEmptyList.toList numbers)
    | Error error -> failwith $"成功するはずでした: {error}"

[<Fact>]
let ``traverseResultMは最初のエラーを返し_その後の要素は調べない`` () =
    let checkedItems = ResizeArray<int>()

    let positive x =
        checkedItems.Add x
        if x > 0 then Ok x else Error $"{x} は正の数ではありません"

    match NonEmptyList.create 1 [ -2; -3; 4 ] |> NonEmptyList.traverseResultM positive with
    | Error error -> Assert.Equal("-2 は正の数ではありません", error)
    | Ok numbers -> failwith $"失敗するはずでした: %A{numbers}"

    Assert.Equal<int list>([ 1; -2 ], List.ofSeq checkedItems)

[<Fact>]
let ``traverseResultMは先頭の要素のエラーも返す`` () =
    match NonEmptyList.create 0 [ 1 ] |> NonEmptyList.traverseResultM (fun x -> if x > 0 then Ok x else Error x) with
    | Error error -> Assert.Equal(0, error)
    | Ok numbers -> failwith $"失敗するはずでした: %A{numbers}"
