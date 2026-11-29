using Microsoft.Extensions.DependencyInjection;
using Messaging;
using Ordering.Domain.AcknowledgeOrder;

namespace Ordering.Infrastructure.AcknowledgeOrder;

// AcknowledgeOrder ワークフローの合成ルート（ルール7）。OrderingModule.AddOrdering() から呼ばれる。
internal static class AcknowledgeOrderCompositionRoot
{
    public static IServiceCollection AddAcknowledgeOrderWorkflow(this IServiceCollection services)
    {
        services.AddScoped<EmailSender>();

        // 保存の依存（OrderStore.SaveAcknowledgmentAsync）だけが自分で SaveChanges を呼ぶ。
        // ワークフロー全体はトランザクションで包まない（外部への副作用を含むため）
        services.AddScoped<AcknowledgeOrderWorkflow>(sp =>
        {
            var orders = sp.GetRequiredService<OrderStore>();
            var email = sp.GetRequiredService<EmailSender>();

            return AcknowledgeOrderImplementation.Create(
                findOrder: orders.FindAsync,
                wasAcknowledged: orders.WasAcknowledgedAsync,
                createLetter: AcknowledgmentLetter.Create,
                sendAcknowledgment: email.SendAsync,
                saveAcknowledgment: orders.SaveAcknowledgmentAsync);
        });

        // 自分のコンテキストの OrderPlaced を受けて、確認メールのワークフローを呼ぶ
        services.AddScoped<IMessageHandler, OrderPlacedAcknowledgmentHandler>();

        return services;
    }
}
