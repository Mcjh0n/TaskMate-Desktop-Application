namespace TaskMate.Contracts;

public sealed record NotificationResponse(
    Guid Id,
    string Event,
    string Title,
    string Body,
    string LocalTarget,
    Guid? TaskId,
    Guid? AgreementId,
    Guid? ApplicationId,
    Guid? ConversationId,
    Guid? ReportId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReadAt);

public sealed record NotificationSummaryResponse(
    int UnreadCount,
    int UnreadConversationCount,
    NotificationResponse[] Items);
