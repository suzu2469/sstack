import { z } from "zod";
import { err, ok, type Result } from "../../lib/result";
import type { ProductStore } from "./product-store";

// 単純な CRUD。入力の検証だけして保存する（ルール11）。
// 「在庫がないと登録できない」のような業務ルールが入ってきたら、catalog/domain にワークフローを作って格上げする。

/** 製品の登録・更新の入力（HTTP の入力 DTO。カタログの外には公開しない） */
export const UpsertProductRequest = z.object({
  productCode: z.string().trim().min(1, "productCode は必須です"),
  name: z.string().trim().min(1, "name は必須です"),
  unitPrice: z.number().min(0, "unitPrice は0以上にしてください"),
});

export const upsert =
  (store: ProductStore) =>
  (body: unknown): Result<undefined, readonly string[]> => {
    const request = UpsertProductRequest.safeParse(body);
    if (!request.success) return err(request.error.issues.map((issue) => issue.message));

    store.save(request.data);
    return ok(undefined);
  };
