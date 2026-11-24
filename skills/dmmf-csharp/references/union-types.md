# C# 15 union 型の注意点

.NET 11（C# 15）で使える。`net11.0` のプロジェクトなら追加設定は不要。

## 宣言と生成

```csharp
public sealed record WidgetCode { /* 制約付きの単純型 */ }
public sealed record GizmoCode { /* 同上 */ }
public union ProductCode(WidgetCode, GizmoCode);

ProductCode code = widgetCode;          // ケースの型から暗黙に変換できる
var code2 = (ProductCode)gizmoCode;     // ラムダの戻り値などで型を確定させたいときはキャスト
```

- ケースの型には既存の型（record、クラス、型パラメーター、他の union）を使う。
- ジェネリックにできる：`public union Result<T, E>(Ok<T>, Err<E>);`
- ケースの型を「入れ子の union」に暗黙変換することはできない。たとえば `AddressNotFound` を `Result<_, AddressValidationError>` に直接は入れられないので、`new Err<AddressValidationError>(new AddressNotFound())` と書く。

## パターンマッチ

```csharp
string Describe(ProductCode code) => code switch
{
    WidgetCode w => $"ウィジェット {w.Value}",
    GizmoCode g => $"ギズモ {g.Value}",
    null => throw new UnreachableException(),
};
```

- union は struct にコンパイルされ、**default 値は中身が null** になる（フィールドの初期値や配列の要素など）。
- 中身の null は `null =>` の腕で受ける。`_` や `var` で受けると、将来ケースを追加したときにコンパイラが漏れを指摘できなくなる。
- ケースの型がすべて null 非許容だと、`null` の腕がなくても警告が出ないことがある。その場合でも default 値が来ると `SwitchExpressionException` になるので、`null` の腕を書く。
- `is` パターンも中身に対して効く：`if (result is Err<PlaceOrderError> err) ...`
- テストでは組み込みの `Value`（object）が便利：`Assert.IsType<Ok<Order>>(result.Value)`

## メンバー

- union にはプロパティやメソッドを足せる（静的なファクトリ `Create` もよい）。
- インスタンスフィールドや自動実装プロパティは持てない。
- **組み込みの `Value` プロパティと名前がぶつかる**ので、足すメンバーは `Code`、`Amount` など別の名前にする。

## union と closed 階層の使い分け

- 既存の型や互いに無関係な型の「どれか」を表す → `union`
- 共通のデータや振る舞いを持つ型の階層を自分で設計する → `closed` な基底 record
  ```csharp
  public closed record GateState;
  public record Closed : GateState;
  public record Open(float Percent) : GateState;
  ```
  closed 階層は宣言したアセンブリの中でしか派生できず、switch の網羅性が効く。途中の派生型も `closed` にしないと、その先は外部で派生できてしまう点に注意。
