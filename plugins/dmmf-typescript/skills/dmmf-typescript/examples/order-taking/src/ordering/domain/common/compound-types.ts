import type { EmailAddress, String50, ZipCode } from "./simple-types";

// 複合型は「検証済みの部品」だけでできているので、普通のオブジェクト型でよい。
// （制約付きの単純型と違い、どう組み合わせても不正な値にならない）
// ルール10: フィールドはすべて readonly にする。

export type PersonalName = {
  readonly firstName: String50;
  readonly lastName: String50;
};

export type CustomerInfo = {
  readonly name: PersonalName;
  readonly emailAddress: EmailAddress;
};

export type Address = {
  readonly addressLine1: String50;
  readonly addressLine2: String50 | undefined;
  readonly city: String50;
  readonly zipCode: ZipCode;
};
