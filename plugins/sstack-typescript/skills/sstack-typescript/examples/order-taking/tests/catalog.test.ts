import { describe, expect, it } from "vitest";
import type { Actor, Product } from "../src/catalog/domain/common/catalog-types";
import { ProductAccessPolicy } from "../src/catalog/domain/common/product-access-policy";
import { CatalogProductCode, Money, ProductName, UnitPrice, UserId } from "../src/catalog/domain/common/simple-types";
import { quotePrice } from "../src/catalog/domain/quote-price";
import { findVisibleProduct, listVisibleProducts } from "../src/catalog/domain/product-queries";
import {
  registerProduct,
  type RegisterProductCommand,
  type SaveProductResult,
  type UnvalidatedProduct,
} from "../src/catalog/domain/register-product";
import { productCodeExists, saveProduct } from "../src/catalog/infrastructure/product-storage";
import { ProductStore } from "../src/catalog/infrastructure/product-store";
import type { Result } from "../src/lib/result";

// カタログのワークフローとポリシーのテスト。依存は関数で渡すだけ。
// テストの名前の（）は、docs/workflows/register-product.qnt と quote-price.qnt のシナリオ（run 〜Test）。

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
  /**
   * 保存先をメモリ上の配列で表す。registeredCodes はステップ3（ProductCodeExists）が見る製品コード。
   * takenAtSave は、ステップ3の後に同時に進んだ登録が先に保存した製品コード（保存のときだけ登録済みになる）
   */
  const workflow = (
    options: { readonly registeredCodes?: readonly string[]; readonly takenAtSave?: readonly string[] } = {},
    saved: Product[] = [],
  ) =>
    registerProduct({
      productCodeExists: (code) => (options.registeredCodes ?? []).includes(CatalogProductCode.value(code)),
      saveProduct: (registered): Promise<SaveProductResult> => {
        const code = CatalogProductCode.value(registered.code);
        const taken = [...(options.registeredCodes ?? []), ...(options.takenAtSave ?? [])].includes(code);
        if (taken || saved.some((p) => p.code === registered.code)) return Promise.resolve("AlreadyRegistered");
        saved.push(registered);
        return Promise.resolve("Added");
      },
    });

  const newProduct: UnvalidatedProduct = { productCode: "W9999", name: "新しいウィジェット", unitPrice: 12, publish: false };
  const command = (actor: Actor, changes: Partial<UnvalidatedProduct> = {}): RegisterProductCommand => ({
    actor,
    product: { ...newProduct, ...changes },
  });

  it("カタログ管理者なら登録でき、製品が保存されてイベントが返る（catalogAdminRegistersProductTest）", async () => {
    const saved: Product[] = [];
    const registered = orFail(await workflow({}, saved)(command(admin)));
    expect(CatalogProductCode.value(registered.product.code)).toBe("W9999");
    expect(registered.product.visibility).toBe("Hidden");
    expect(saved).toEqual([registered.product]);
  });

  it("publish なら公開中で登録する（publishedProductIsRegisteredAsPublishedTest）", async () => {
    const registered = orFail(await workflow()(command(admin, { publish: true })));
    expect(registered.product.visibility).toBe("Published");
  });

  it("顧客は登録できず、何も保存されない（customerIsNotAuthorizedTest）", async () => {
    const saved: Product[] = [];
    expect(await workflow({}, saved)(command(shopper))).toMatchObject({ ok: false, error: { kind: "NotAuthorized" } });
    expect(saved).toEqual([]);
  });

  it("匿名なら、入力が正しくなくても権限がないで終わる（anonymousWithMalformedInputIsNotAuthorizedTest）", async () => {
    expect(await workflow()(command({ kind: "Anonymous" }, { productCode: "X1" }))).toMatchObject({
      ok: false,
      error: { kind: "NotAuthorized" },
    });
  });

  it("製品コードの形式が不正なら検証エラーで、何も保存しない（malformedProductCodeIsValidationErrorTest）", async () => {
    const saved: Product[] = [];
    expect(await workflow({}, saved)(command(admin, { productCode: "X1" }))).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "ProductCode" } },
    });
    expect(saved).toEqual([]);
  });

  it("製品名が空か100文字を超えたら検証エラー（malformedNameIsValidationErrorTest）", async () => {
    for (const name of ["", "あ".repeat(101)]) {
      expect(await workflow()(command(admin, { name }))).toMatchObject({
        ok: false,
        error: { kind: "Validation", error: { fieldName: "Name" } },
      });
    }
  });

  it("単価が1000を超えたら検証エラー（unitPriceOverLimitIsValidationErrorTest）", async () => {
    expect(await workflow()(command(admin, { unitPrice: 1000.01 }))).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "UnitPrice" } },
    });
  });

  it("登録済みの製品コードはステップ3で登録済みの製品コードになり、何も保存しない（duplicateProductCodeIsRejectedTest）", async () => {
    const saved: Product[] = [];
    expect(await workflow({ registeredCodes: ["W9999"] }, saved)(command(admin))).toMatchObject({
      ok: false,
      error: { kind: "DuplicateProductCode" },
    });
    expect(saved).toEqual([]);
  });

  it("ステップ3を通っても、保存のときに同時に進んだ登録に先を越されていたら、登録済みの製品コードで何も保存しない（lostRaceAtSaveIsDuplicateTest）", async () => {
    const saved: Product[] = [];
    const result = await workflow({ takenAtSave: ["W9999"] }, saved)(command(admin));
    expect(result).toMatchObject({ ok: false, error: { kind: "DuplicateProductCode" } });
    expect(saved).toEqual([]);
  });
});

describe("製品の登録の保存先（SaveProduct の実装）", () => {
  it("登録済みの製品コードは上書きせず、登録済みと答える", async () => {
    const store = new ProductStore();
    const before = store.find("W1234");
    expect(await saveProduct(store)(product("W1234", 999, false))).toBe("AlreadyRegistered");
    expect(store.find("W1234")).toEqual(before);
  });

  it("まだ登録されていない製品コードなら追加する", async () => {
    const store = new ProductStore();
    expect(await saveProduct(store)(product("W4321", 8, true))).toBe("Added");
    expect(store.find("W4321")).toMatchObject({ productCode: "W4321", unitPrice: 8, isPublished: true });
  });

  it("同じ製品コードの登録が2つ同時に進み、どちらもステップ3を通っても、先の製品だけが残る（lostRaceAtSaveIsDuplicateTest）", async () => {
    const store = new ProductStore();
    // 2つの登録が、どちらも保存の前にステップ3（ProductCodeExists）を通った状態を作る
    const neverRegisteredYet = () => false;
    const first = registerProduct({ productCodeExists: neverRegisteredYet, saveProduct: saveProduct(store) });
    const second = registerProduct({ productCodeExists: neverRegisteredYet, saveProduct: saveProduct(store) });
    expect(productCodeExists(store)(orFail(CatalogProductCode.create("ProductCode", "W9999")))).toBe(false);

    const firstCommand: RegisterProductCommand = { actor: admin, product: { productCode: "W9999", name: "先の製品", unitPrice: 12, publish: false } };
    const secondCommand: RegisterProductCommand = { actor: admin, product: { productCode: "W9999", name: "後の製品", unitPrice: 30, publish: true } };
    const [firstResult, secondResult] = await Promise.all([first(firstCommand), second(secondCommand)]);

    expect(firstResult.ok).toBe(true);
    expect(secondResult).toMatchObject({ ok: false, error: { kind: "DuplicateProductCode" } });
    expect(store.find("W9999")).toMatchObject({ name: "先の製品", unitPrice: 12, isPublished: false });
  });
});

describe("見積もり（クエリのワークフロー）", () => {
  // 実装の ProductStore の初期データと同じカタログ（G999 は非公開）
  const catalog = [product("W1234", 10, true), product("W5678", 25, true), product("G123", 3.5, true), product("G999", 50, false)];
  const workflow = (products: readonly Product[] = catalog) =>
    quotePrice((code) => products.find((p) => p.code === code));
  const amounts = (quote: { readonly subtotal: Money; readonly discount: Money; readonly total: Money }) => ({
    subtotal: Money.value(quote.subtotal),
    discount: Money.value(quote.discount),
    total: Money.value(quote.total),
  });

  it("小計が1000以上なら5パーセント引き（discountFromThresholdTest）", () => {
    const quote = orFail(workflow()({ lines: [{ productCode: "W1234", quantity: 100 }] }));
    expect(amounts(quote)).toEqual({ subtotal: 1000, discount: 50, total: 950 });
    expect(quote.lines.map((line) => CatalogProductCode.value(line.productCode))).toEqual(["W1234"]);
  });

  it("小計が1000未満なら割引はない（noDiscountBelowThresholdTest）", () => {
    const quote = orFail(workflow()({ lines: [{ productCode: "W1234", quantity: 99 }] }));
    expect(amounts(quote)).toEqual({ subtotal: 990, discount: 0, total: 990 });
  });

  it("割引の0.01未満は切り捨てる: 小計 1004.50 の5%は 50.225 なので割引は 50.22（discountIsRoundedDownTest）", () => {
    const quote = orFail(workflow()({ lines: [{ productCode: "G123", quantity: 287 }] }));
    expect(amounts(quote)).toEqual({ subtotal: 1004.5, discount: 50.22, total: 954.28 });
  });

  it("文書の例: 小計 1234.56 の5%は 61.728 なので割引は 61.72、合計は 1172.84（documentRoundingExampleTest）", () => {
    const quote = orFail(workflow([product("W1234", 617.28, true)])({ lines: [{ productCode: "W1234", quantity: 2 }] }));
    expect(amounts(quote)).toEqual({ subtotal: 1234.56, discount: 61.72, total: 1172.84 });
  });

  it("明細がなければ検証エラー（emptyLinesIsValidationErrorTest）", () => {
    expect(workflow()({ lines: [] })).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "Lines" } },
    });
  });

  it("製品コードの形式が正しくなければ検証エラー（malformedProductCodeIsValidationErrorTest）", () => {
    expect(workflow()({ lines: [{ productCode: "X1", quantity: 1 }] })).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "ProductCode" } },
    });
  });

  it("数量が1〜10000の範囲外なら検証エラー（quantityOutOfRangeIsValidationErrorTest）", () => {
    expect(workflow()({ lines: [{ productCode: "W1234", quantity: 10001 }] })).toMatchObject({
      ok: false,
      error: { kind: "Validation", error: { fieldName: "Quantity" } },
    });
  });

  it("カタログにない製品は見つからない（unknownProductIsNotFoundTest）", () => {
    expect(workflow()({ lines: [{ productCode: "W0001", quantity: 1 }] })).toEqual({
      ok: false,
      error: { kind: "ProductNotFound", productCode: "W0001" },
    });
  });

  it("非公開の製品は、誰が頼んでも（カタログ管理者でも）ない製品と同じく見つからない（hiddenProductIsNotFoundTest）", () => {
    // 見積もりの入力に操作する人はないので、カタログ管理者が頼んでも同じ答えになる
    expect(workflow()({ lines: [{ productCode: "G999", quantity: 1 }] })).toEqual({
      ok: false,
      error: { kind: "ProductNotFound", productCode: "G999" },
    });
    // ない製品と同じ答え（非公開の製品があることを漏らさない）
    expect(workflow(catalog.filter((p) => p.visibility === "Published"))({ lines: [{ productCode: "G999", quantity: 1 }] })).toEqual(
      workflow()({ lines: [{ productCode: "G999", quantity: 1 }] }),
    );
  });

  it("公開中の製品と一緒でも、非公開の製品が1つあれば見積もりは出さない（hiddenProductAmongPublishedIsNotFoundTest）", () => {
    const result = workflow()({
      lines: [
        { productCode: "W1234", quantity: 1 },
        { productCode: "G999", quantity: 1 },
      ],
    });
    expect(result).toEqual({ ok: false, error: { kind: "ProductNotFound", productCode: "G999" } });
  });
});
