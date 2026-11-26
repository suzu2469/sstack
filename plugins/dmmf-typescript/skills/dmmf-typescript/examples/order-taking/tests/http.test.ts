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
  it("正しい注文なら契約の形のイベントを返す", async () => {
    const response = await post(orderForm("taro@example.com"));
    expect(response.status).toBe(200);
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
      { type: "OrderAcknowledgmentSent", data: { orderId: "ORDER-001", emailAddress: "taro@example.com" } },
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
});

describe("カタログ", () => {
  it("登録した製品を読み取れる", async () => {
    const put = await app.request("/products", {
      method: "PUT",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ productCode: "G999", name: "大きなギズモ", unitPrice: 8 }),
    });
    expect(put.status).toBe(204);

    const get = await app.request("/products/G999");
    expect(await get.json()).toEqual({ productCode: "G999", name: "大きなギズモ", unitPrice: 8 });
  });
});
