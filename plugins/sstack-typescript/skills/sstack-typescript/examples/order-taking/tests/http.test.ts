import { describe, expect, it } from "vitest";
import { createApp } from "../src/host/app";

// HTTP の入口から出口までを通すテスト。サーバーを起動せず、Hono の app.request で呼ぶ。
// ドメインのテストでは見えない、DTO の変換・組み立て・エンドポイントの誤りを見つける。

const app = createApp({ log: () => {} });

const post = (body: unknown) =>
  app.request("/orders", {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify(body),
  });

const address = { addressLine1: "千代田1-1", city: "千代田区", zipCode: "100-0001" };

const orderForm = (emailAddress: string) => ({
  orderId: "ORDER-001",
  customerInfo: { firstName: "太郎", lastName: "山田", emailAddress },
  shippingAddress: address,
  billingAddress: address,
  lines: [{ orderLineId: "LINE-1", productCode: "W1234", quantity: 2 }],
});

describe("POST /orders", () => {
  it("正しい注文なら 202 と契約の形のイベントを返す（在庫の引き当てと確認メールはこの後イベントで行う）", async () => {
    const response = await post(orderForm("taro@example.com"));
    expect(response.status).toBe(202);
    expect(await response.json()).toEqual([
      {
        type: "OrderPlaced",
        data: {
          orderId: "ORDER-001",
          amountToBill: 20,
          lines: [{ orderLineId: "LINE-1", productCode: "W1234", quantity: 2, linePrice: 20 }],
        },
      },
      { type: "BillableOrderPlaced", data: { orderId: "ORDER-001", amountToBill: 20 } },
    ]);
  });

  it("業務ルール違反は 400 と検証エラーを返す", async () => {
    const response = await post(orderForm("not-an-email"));
    expect(response.status).toBe(400);
    expect(await response.json()).toMatchObject({ code: "ValidationError", fieldName: "EmailAddress" });
  });

  it("項目が足りなければドメインが必須エラーを返す", async () => {
    const response = await post({ ...orderForm("taro@example.com"), orderId: undefined });
    expect(response.status).toBe(400);
    expect(await response.json()).toMatchObject({ code: "ValidationError", fieldName: "OrderId" });
  });

  it("JSON の形が違えば 400 を返す", async () => {
    const response = await post({ ...orderForm("taro@example.com"), lines: "W1234" });
    expect(response.status).toBe(400);
    expect(await response.json()).toMatchObject({ code: "InvalidRequest" });
  });

  it("明細のない注文は 400 と検証エラーを返す", async () => {
    const response = await post({ ...orderForm("taro@example.com"), lines: [] });
    expect(response.status).toBe(400);
    expect(await response.json()).toMatchObject({ code: "ValidationError", fieldName: "Lines" });
  });
});

describe("カタログ", () => {
  const admin = { "x-user-id": "admin-1", "x-role": "catalog-admin" };
  const customer = { "x-user-id": "user-1" };

  const request = (method: string, path: string, headers: Record<string, string>, body?: unknown) =>
    app.request(path, {
      method,
      headers: { "content-type": "application/json", ...headers },
      ...(body === undefined ? {} : { body: JSON.stringify(body) }),
    });

  it("カタログ管理者は製品を登録でき、非公開の製品は管理者にだけ見える", async () => {
    const registered = await request("POST", "/products", admin, {
      productCode: "W4321",
      name: "新しいウィジェット",
      unitPrice: 8,
      publish: false,
    });
    expect(registered.status).toBe(201);
    expect(await registered.json()).toEqual({
      productCode: "W4321",
      name: "新しいウィジェット",
      unitPrice: 8,
      isPublished: false,
    });

    expect((await request("GET", "/products/W4321", admin)).status).toBe(200);
    expect((await request("GET", "/products/W4321", customer)).status).toBe(404);
  });

  it("顧客は製品を登録できない", async () => {
    const response = await request("POST", "/products", customer, { productCode: "W4322", name: "x", unitPrice: 1 });
    expect(response.status).toBe(403);
    expect(await response.json()).toMatchObject({ code: "NotAuthorized" });
  });

  it("見積もりは割引を計算して返す", async () => {
    const response = await request("POST", "/products/quote", customer, {
      lines: [{ productCode: "W1234", quantity: 100 }],
    });
    expect(response.status).toBe(200);
    expect(await response.json()).toMatchObject({ subtotal: 1000, discount: 50, total: 950 });
  });

  it("見積もりの割引は 0.01 未満を切り捨てる（小計 1004.50 → 割引 50.22）", async () => {
    const response = await request("POST", "/products/quote", {}, { lines: [{ productCode: "G123", quantity: 287 }] });
    expect(response.status).toBe(200);
    expect(await response.json()).toMatchObject({ subtotal: 1004.5, discount: 50.22, total: 954.28 });
  });

  it("カタログ管理者が頼んでも、非公開の製品の見積もりは 404（ない製品と同じ答え）", async () => {
    const hidden = await request("POST", "/products/quote", admin, { lines: [{ productCode: "G999", quantity: 1 }] });
    const missing = await request("POST", "/products/quote", admin, { lines: [{ productCode: "W0001", quantity: 1 }] });
    expect(hidden.status).toBe(404);
    expect(await hidden.json()).toMatchObject({ code: "ProductNotFound", fieldName: "ProductCode" });
    expect(missing.status).toBe(404);
  });

  it("登録済みの製品コードは 409 で、登録済みの製品は上書きしない", async () => {
    const response = await request("POST", "/products", admin, {
      productCode: "W1234",
      name: "上書きしようとした製品",
      unitPrice: 999,
      publish: true,
    });
    expect(response.status).toBe(409);
    expect(await response.json()).toMatchObject({ code: "DuplicateProductCode" });
    expect(await (await request("GET", "/products/W1234", admin)).json()).toMatchObject({ name: "ウィジェット（小）", unitPrice: 10 });
  });
});
