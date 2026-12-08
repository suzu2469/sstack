import type { Actor } from "../domain/common/catalog-types";
import { UserId } from "../domain/common/simple-types";

/**
 * リクエストから「操作している人」を作る。
 * 本番では認証（JWT など）から作る。ここでは仮に x-user-id と x-role ヘッダーを使う。
 */
export const actorFrom = (header: (name: string) => string | undefined): Actor => {
  const userId = UserId.create("UserId", header("x-user-id") ?? "");
  if (!userId.ok) return { kind: "Anonymous" };
  return header("x-role") === "catalog-admin"
    ? { kind: "CatalogAdmin", userId: userId.value }
    : { kind: "Customer", userId: userId.value };
};
