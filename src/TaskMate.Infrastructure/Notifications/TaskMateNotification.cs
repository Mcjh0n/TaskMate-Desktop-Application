namespace TaskMate.Infrastructure.Notifications;

/// <summary>Notifications store only fixed copy, a local target, and related record IDs.</summary>
public sealed class TaskMateNotification
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Event { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string LocalTarget { get; set; } = string.Empty;
    public Guid? TaskId { get; set; }
    public Guid? AgreementId { get; set; }
    public Guid? ApplicationId { get; set; }
    public Guid? ConversationId { get; set; }
    public Guid? ReportId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
}
