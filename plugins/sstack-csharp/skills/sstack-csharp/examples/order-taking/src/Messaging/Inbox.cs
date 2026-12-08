namespace Messaging;

/// <summary>
/// 受け取る側のコンテキストの「処理済みのメッセージ」の記録（本番では DbContext のテーブル）。
/// 状態の変更と同じ単位（DbContext と同じスコープ）で記録し、SaveChangesAsync で1つのトランザクションとして反映する。
/// </summary>
public interface IInbox
{
    bool IsProcessed(Guid messageId);

    void MarkProcessed(Guid messageId);

    /// <summary>まだ反映していない変更（処理済みの記録を含む）を、1つのトランザクションで反映する</summary>
    Task SaveChangesAsync();
}

public static class Inbox
{
    /// <summary>
    /// 同じメッセージを2回処理しない（冪等。ルール15）。
    /// 処理済みの記録は、ワークフローの保存（保存の依存の中の SaveChangesAsync）と同じトランザクションで反映される。
    /// ワークフローが保存しなかったとき（ドメインのエラー）は、最後に処理済みの記録だけを反映する。
    /// handle が例外を投げたら何も反映されず、メッセージはもう一度配信される。
    /// 処理済みの記録で2回目を捨てるので、ここを通るハンドラーは「あとで送り直す」と答えない（いつも Handled）。
    /// </summary>
    public static async Task<HandlingOutcome> ReceiveOnceAsync(IInbox inbox, Guid messageId, Func<Task> handle)
    {
        if (inbox.IsProcessed(messageId)) return new Handled();

        inbox.MarkProcessed(messageId);
        await handle();
        await inbox.SaveChangesAsync();
        return new Handled();
    }
}
