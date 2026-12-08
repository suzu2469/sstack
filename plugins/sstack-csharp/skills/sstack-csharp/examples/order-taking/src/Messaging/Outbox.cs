namespace Messaging;

/// <summary>
/// アウトボックスに記録するメッセージ（ルール15）。
/// 状態の保存と同じトランザクションで記録し、コミット後に OutboxRelay が配信する。
/// Payload は送り手の Contracts のイベント DTO。本番では JSON にシリアライズしてテーブルに保存する。
/// </summary>
public sealed record OutboxMessage(Guid Id, object Payload, DateTimeOffset OccurredAt)
{
    public static OutboxMessage Create(object payload, DateTimeOffset occurredAt) =>
        new(Guid.NewGuid(), payload, occurredAt);
}

/// <summary>各コンテキストのアウトボックス（本番では各コンテキストの DB のテーブル）</summary>
public interface IOutboxSource
{
    IReadOnlyList<OutboxMessage> GetPending();

    void MarkDispatched(Guid messageId);
}

// ---- ハンドラーの答え ----

/// <summary>メッセージを処理し終えた（ドメインのエラーで何も反映しなかった場合も含む）</summary>
public sealed record Handled;

/// <summary>
/// あとで送り直してほしい（送信サービスが受け付けなかったなど、もう一度届けば処理できる見込みがある）。
/// メッセージは配信済みにならず、次の配信でもう一度届く。
/// </summary>
public sealed record RetryLater(string Reason);

/// <summary>
/// ハンドラーの答え。「あとで送り直す」は例外ではなく値で返す。
/// 例外はインフラの障害だけに使う（そのときもメッセージは配信済みにならず、次の配信でもう一度届く）。
/// </summary>
public union HandlingOutcome(Handled, RetryLater);

/// <summary>
/// イベントハンドラー。同じメッセージが2回以上届くことがある（少なくとも1回の配信）ので、
/// 実装は冪等にする（Inbox.ReceiveOnceAsync を使い、処理済みのメッセージ ID を、状態の保存と同じトランザクションで記録する）。
/// ハンドラーに書くのは、腐敗防止層での変換・重複の除外・ワークフローの呼び出しだけ。業務の判断はワークフローに置く。
/// </summary>
public interface IMessageHandler
{
    bool CanHandle(object payload);

    Task<HandlingOutcome> HandleAsync(OutboxMessage message);
}

/// <summary>特定のイベント DTO を受け取るハンドラーの基底クラス</summary>
public abstract class MessageHandler<TEvent> : IMessageHandler where TEvent : class
{
    public bool CanHandle(object payload) => payload is TEvent;

    public Task<HandlingOutcome> HandleAsync(OutboxMessage message) => HandleAsync(message.Id, (TEvent)message.Payload);

    protected abstract Task<HandlingOutcome> HandleAsync(Guid messageId, TEvent @event);
}
