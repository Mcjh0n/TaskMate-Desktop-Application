namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskMateRatingScore
{
    public Guid Id { get; set; }
    public Guid RatingId { get; set; }
    public string Dimension { get; set; } = string.Empty;
    public int Score { get; set; }
}
