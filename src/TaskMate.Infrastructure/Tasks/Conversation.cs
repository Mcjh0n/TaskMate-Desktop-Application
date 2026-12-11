namespace TaskMate.Infrastructure.Tasks;

public sealed class Conversation
{
    public Guid Id { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid TaskId { get; set; }
    public Guid PosterId { get; set; }
    public Guid ApplicantId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ClosedAt { get; set; }
    public Guid? ClosedBy { get; set; }
    public ICollection<ConversationMessage> Messages { get; set; } = new List<ConversationMessage>();
    public TaskMateApplication Application { get; set; } = null!;
}
