// 流れは docs/workflows/acknowledge-order.md（ワークフローの文書）、守る性質は docs/workflows/acknowledge-order.qnt（形式仕様）。型より先にそちらを読む。
using Ordering.Domain.Common;
using SharedKernel;

namespace Ordering.Domain.AcknowledgeOrder;

// =====================================================================
// 「確認メールを送る」ワークフロー（コマンド）
// 注文を受け付けたこと（OrderPlaced）を、アウトボックス経由で受け取って動く。
// 本の PlaceOrder では最後のステップだったが、メール送信は外の世界への副作用で、注文の保存と同じトランザクションに入れられない。
// そこで、保存（コミット）が済んでから動く別のワークフローに分けた（本の「長く続くワークフローは、外の世界を待つところで分ける」）。
//
// 外部への副作用を含むので、このワークフローはトランザクションで包まない。
// 2回目の送信は、業務の記録（この注文に確認メールを送ったか）で防ぐ。
// =====================================================================

// ---- 入力 ----
public sealed record AcknowledgeOrderCommand(OrderId OrderId);

// ---- 出力 ----
public sealed record OrderAcknowledgmentSent(OrderId OrderId, EmailAddress EmailAddress);

/// <summary>すでに送ってあるので送らなかった（同じイベントが2回届いた場合など）</summary>
public sealed record AlreadyAcknowledged;

/// <summary>
/// 送信サービスが受け付けなかった（文書の NotSent。本と同じく、注文の失敗にはしない）。何も保存しない。
/// 受け取るハンドラーが「あとで送り直す」と答え、OrderPlaced がもう一度届いたときに送り直す。
/// </summary>
public sealed record AcknowledgmentNotSent;

public union AcknowledgeOrderResult(OrderAcknowledgmentSent, AlreadyAcknowledged, AcknowledgmentNotSent);

// ---- エラー ----
public sealed record OrderNotFound(OrderId OrderId);

// ---- 依存（I/O） ----
public sealed record HtmlString(string Value);

public sealed record OrderAcknowledgment(EmailAddress EmailAddress, HtmlString Letter);

public delegate HtmlString CreateOrderAcknowledgmentLetter(PricedOrder order);

public sealed record Sent;
public sealed record NotSent;
public union SendResult(Sent, NotSent);

public delegate Task<SendResult> SendOrderAcknowledgment(OrderAcknowledgment acknowledgment);

/// <summary>この注文に確認メールを送ったか</summary>
public delegate Task<bool> WasAcknowledged(OrderId orderId);

/// <summary>確認メールを送ったことと、他のコンテキストに知らせるイベントを、まとめて保存する</summary>
public delegate Task SaveAcknowledgment(OrderAcknowledgmentSent acknowledgment);

// ---- ワークフロー本体 ----
// 読み込み（注文、送ったかどうか）→ 判断 → 送信 → 保存（送ったことの記録）
public delegate Task<Result<AcknowledgeOrderResult, OrderNotFound>> AcknowledgeOrderWorkflow(AcknowledgeOrderCommand command);
