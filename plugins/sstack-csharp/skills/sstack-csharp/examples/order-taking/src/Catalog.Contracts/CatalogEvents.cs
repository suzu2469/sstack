namespace Catalog.Contracts;

// カタログ コンテキストが外に公開するイベント（検索インデックスの更新などに使う）。
// ドメイン型は使わず、プリミティブだけで表す。

public sealed record ProductRegisteredDto(string ProductCode, string Name, decimal UnitPrice, bool IsPublished);
