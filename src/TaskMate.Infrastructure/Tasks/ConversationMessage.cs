namespace TaskMate.Infrastructure.Tasks;

/// <summary>
/// Append-only and private to the conversation participants.
/// </summary>
public sealed class ConversationMessage
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public Conversation Conversation { get; set; } = null!;
}
