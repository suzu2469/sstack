namespace Ordering.Domain.Common;

// 複合型は「検証済みの部品」だけでできているので、位置指定レコードでよい。
// （制約付きの単純型と違い、どう組み合わせても不正な値にならない）

public sealed record PersonalName(String50 FirstName, String50 LastName);

public sealed record CustomerInfo(PersonalName Name, EmailAddress EmailAddress);

public sealed record Address(
    String50 AddressLine1,
    String50? AddressLine2,
    String50 City,
    ZipCode ZipCode);
