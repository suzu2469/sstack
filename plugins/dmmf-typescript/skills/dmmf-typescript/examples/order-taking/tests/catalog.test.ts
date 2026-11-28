import { describe, expect, it } from "vitest";
import type { Actor, Product } from "../src/catalog/domain/common/catalog-types";
import { ProductAccessPolicy } from "../src/catalog/domain/common/product-access-policy";
import { CatalogProductCode, Money, ProductName, UnitPrice, UserId } from "../src/catalog/domain/common/simple-types";
import { quotePrice } from "../src/catalog/domain/quote-price";
import { findVisibleProduct, listVisibleProducts } from "../src/catalog/domain/product-queries";
import { registerProduct, type RegisterProductCommand } from "../src/catalog/domain/register-product";
import type { Result } from "../src/lib/result";

// カタログのワークフローとポリシーのテスト。依存は関数で渡すだけ

const orFail = <T, E>(result: Result<T, E>): T => {
  if (!result.ok) throw new Error(`テストデータが不正です: ${JSON.stringify(result.error)}`);
  return result.value;
};

const admin: Actor = { kind: "CatalogAdmin", userId: orFail(UserId.create("UserId", "admin-1")) };
const shopper: Actor = { kind: "Customer", userId: orFail(UserId.create("UserId", "user-1")) };

const product = (code: string, unitPrice: number, published: boolean): Product => ({
  code: orFail(CatalogProductCode.create("ProductCode", code)),
  name: orFail(ProductName.create("Name", `製品 ${code}`)),
  unitPrice: orFail(UnitPrice.create("UnitPrice", unitPrice)),
  visibility: published ? "Published" : "Hidden",
});

describe("ポリシー", () => {
  it("非公開の製品はカタログ管理者だけが見られる", () => {
    expect(ProductAccessPolicy.canView(admin, "Hidden")).toBe(true);
    expect(ProductAccessPolicy.canView(shopper, "Hidden")).toBe(false);
    expect(ProductAccessPolicy.canView({ kind: "Anonymous" }, "Hidden")).toBe(false);
    expect(ProductAccessPolicy.canView({ kind: "Anonymous" }, "Published")).toBe(true);
  });
});

describe("薄いクエリ", () => {
  const products = [product("W1234", 10, true), product("G999", 50, false)];
  const codes = (list: readonly Product[]) => list.map((p) => CatalogProductCode.value(p.code));

  it("一覧には、操作している人が見てよい製品だけが出る", () => {
    expect(codes(listVisibleProducts(() => products)(shopper))).toEqual(["W1234"]);
    expect(codes(listVisibleProducts(() => products)(admin))).toEqual(["W1234", "G999"]);
  });

  it("非公開の製品は、顧客には見つからない扱いになる", () => {
    const find = findVisibleProduct((code) => products.find((p) => p.code === code));
    const hidden = orFail(CatalogProductCode.create("ProductCode", "G999"));
    expect(find(shopper, hidden)).toBeUndefined();
    expect(find(admin, hidden)?.visibility).toBe("Hidden");
  });
});

describe("製品の登録（コマンドのワークフロー）", () => {
  const workflow = (existingCodes: readonly string[] = [], saved: Product[] = []) =>
    registerProduct({
      productCodeExists: (code) => existingCodes.includes(CatalogProductCode.value(code)),
      saveProduct: (registered) => {
        saved.push(registered);
        return Promise.resolve();
      },
    });

  const command = (actor: Actor, productCode = "W9999"): RegisterProductCommand => ({
    actor,
    product: { productCode, name: "新しいウィジェット", unitPrice: 12, publish: false },
  });

  it("カタログ管理者なら登録でき、製品が保存されてイベントが返る", async () => {
    const saved: Product[] = [];
    const registered = orFail(await workflow([], saved)(command(admin)));
    expect(CatalogProductCode.value(registered.product.code)).toBe("W9999");
    expect(registered.product.visibility).toBe("Hidden");
    expect(saved).toEqual([registered.product]);
  });

  it("顧客は登録できず、何も保存されない", async () => {
    const saved: Product[] = [];
    expect(await workflow([], saved)(command(shopper))).toMatchObject({ ok: false, error: { kind: "NotAuthorized" } });
    expect(saved).toEqual([]);
  });

  it("登録済みの製品コードは登録できない", async () => {
    expect(await workflow(["W9999"])(command(admin))).toMatchObject({
      ok: false,
      error: { kind: "DuplicateProductCode" },
    });
  });

  it("製品コードの形式が不正なら検証エラー", async () => {
    expect(await workflow()(command(admin, "X1"))).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "ProductCode" } },
    });
  });
});

describe("見積もり（クエリのワークフロー）", () => {
  const workflow = (products: readonly Product[]) =>
    quotePrice((code) => products.find((p) => p.code === code));

  it("小計が1000以上なら5パーセント引き", () => {
    const quote = orFail(
      workflow([product("W1234", 10, true)])({ actor: shopper, lines: [{ productCode: "W1234", quantity: 100 }] }),
    );
    expect(Money.value(quote.subtotal)).toBe(1000);
    expect(Money.value(quote.discount)).toBe(50);
    expect(Money.value(quote.total)).toBe(950);
  });

  it("顧客には非公開の製品は見つからない扱いになる", () => {
    const result = workflow([product("G999", 50, false)])({
      actor: shopper,
      lines: [{ productCode: "G999", quantity: 1 }],
    });
    expect(result).toMatchObject({ ok: false, error: { kind: "ProductNotFound" } });
  });

  it("カタログ管理者は非公開の製品も見積もれる", () => {
    const quote = orFail(
      workflow([product("G999", 50, false)])({ actor: admin, lines: [{ productCode: "G999", quantity: 2 }] }),
    );
    expect(Money.value(quote.total)).toBe(100);
  });

  it("見積もる製品が空なら検証エラー", () => {
    expect(workflow([])({ actor: shopper, lines: [] })).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "Lines" } },
    });
  });
});
