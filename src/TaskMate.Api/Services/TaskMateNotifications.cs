using Microsoft.EntityFrameworkCore;
using TaskMate.Infrastructure.Notifications;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Api.Services;

public sealed class TaskMateNotifications(TaskMateDbContext db)
{
    public async Task SendAsync(
        Guid recipientId,
        string eventName,
        string localTarget,
        Guid? taskId = null,
        Guid? agreementId = null,
        Guid? applicationId = null,
        Guid? conversationId = null,
        Guid? reportId = null,
        CancellationToken cancellationToken = default)
    {
        if (!TaskMateAlertCatalog.TryGet(eventName, out var copy))
            throw new InvalidOperationException("The notification event is not supported.");
        if (string.IsNullOrWhiteSpace(localTarget) || !localTarget.StartsWith("/", StringComparison.Ordinal)
            || localTarget.StartsWith("//", StringComparison.Ordinal) || localTarget.Length > 500)
            throw new InvalidOperationException("Notification targets must be local paths.");
        if (!await db.Users.AnyAsync(item => item.Id == recipientId, cancellationToken))
            return;

        db.Notifications.Add(new TaskMateNotification
        {
            Id = Guid.NewGuid(),
            UserId = recipientId,
            Event = eventName,
            Title = copy.Title,
            Body = copy.Body,
            LocalTarget = localTarget,
            TaskId = taskId,
            AgreementId = agreementId,
            ApplicationId = applicationId,
            ConversationId = conversationId,
            ReportId = reportId,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
