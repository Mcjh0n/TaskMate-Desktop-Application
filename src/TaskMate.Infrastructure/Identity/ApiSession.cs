namespace TaskMate.Infrastructure.Identity;

/// <summary>
/// Stores only a hash of the opaque desktop bearer token.
/// </summary>
public sealed class ApiSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public TaskMateUser User { get; set; } = null!;
}
