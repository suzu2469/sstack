namespace OrderTaking.Catalog;

// カタログ コンテキストが外に公開する契約。
// 他のコンテキストはこの型と ProductQueries / ProductCommands だけに依存し、内部の保存形式には依存しない。

public sealed record ProductSummary(string ProductCode, string Name, decimal UnitPrice);

public sealed record UpsertProductRequest(string? ProductCode, string? Name, decimal UnitPrice);
