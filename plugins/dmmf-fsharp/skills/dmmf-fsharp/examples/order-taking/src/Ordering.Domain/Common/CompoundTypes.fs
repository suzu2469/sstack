namespace Ordering.Domain.Common

// 複合型は「検証済みの部品」だけでできているので、普通のレコードでよい。
// （制約付きの単純型と違い、どう組み合わせても不正な値にならない）

type PersonalName =
    { FirstName: String50
      LastName: String50 }

type CustomerInfo =
    { Name: PersonalName
      EmailAddress: EmailAddress }

type Address =
    { AddressLine1: String50
      AddressLine2: String50 option
      City: String50
      ZipCode: ZipCode }
