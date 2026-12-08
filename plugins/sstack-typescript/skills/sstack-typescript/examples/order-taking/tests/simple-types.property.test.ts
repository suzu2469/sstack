import fc from "fast-check";
import { describe, expect, it } from "vitest";
import { ProductCode, String50, UnitQuantity } from "../src/ordering/domain/common/simple-types";

// プロパティベーステスト: 制約付きの型の create が、仕様どおりの値だけを受け付けることを
// 大量のランダムな入力で確かめる。例を手で選ぶテストより、境界の漏れを見つけやすい。

describe("String50", () => {
  it("空白でなく50文字以内なら成功し、value で元の文字列に戻る", () => {
    fc.assert(
      fc.property(fc.string({ maxLength: 80 }), (input) => {
        const result = String50.create("Name", input);
        const shouldSucceed = input.trim() !== "" && input.length <= 50;
        expect(result.ok).toBe(shouldSucceed);
        if (result.ok) expect(String50.value(result.value)).toBe(input);
      }),
    );
  });
});

describe("UnitQuantity", () => {
  it("1〜1000の整数だけを受け付ける", () => {
    fc.assert(
      fc.property(fc.oneof(fc.integer({ min: -5000, max: 5000 }), fc.double({ noNaN: true })), (input) => {
        const shouldSucceed = Number.isInteger(input) && input >= 1 && input <= 1000;
        expect(UnitQuantity.create("Quantity", input).ok).toBe(shouldSucceed);
      }),
    );
  });
});

describe("ProductCode", () => {
  it("正しい製品コードは create してから value で元に戻る", () => {
    const widget = fc.stringMatching(/^W\d{4}$/);
    const gizmo = fc.stringMatching(/^G\d{3}$/);
    fc.assert(
      fc.property(fc.oneof(widget, gizmo), (code) => {
        const result = ProductCode.create("ProductCode", code);
        expect(result.ok && ProductCode.value(result.value)).toBe(code);
      }),
    );
  });
});
