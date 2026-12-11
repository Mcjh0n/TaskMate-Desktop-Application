namespace TaskMate.Contracts;

public sealed record ConversationSummaryResponse(
    Guid Id,
    Guid TaskId,
    Guid ApplicationId,
    string TaskTitle,
    string OtherParticipantName,
    bool IsClosed,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastMessageAt,
    int UnreadCount);

public sealed record ConversationMessageRequest(string Body);

public sealed record ConversationMessageResponse(
    Guid Id,
    Guid SenderId,
    string SenderName,
    string Body,
    DateTimeOffset CreatedAt);

public sealed record ConversationResponse(
    ConversationSummaryResponse Conversation,
    ConversationMessageResponse[] Messages);
