namespace TaskMate.Contracts;

public sealed record RatingScoreRequest(string Dimension, int Score);

public sealed record SubmitRatingRequest(
    int OverallExperience,
    string? Comment = null,
    RatingScoreRequest[]? Scores = null);

public sealed record PendingRatingResponse(
    Guid AgreementId,
    Guid TaskId,
    string TaskTitle,
    string RateeName,
    string Direction,
    int DaysLeft);

public sealed record RatingScoreResponse(string Dimension, int Score);

public sealed record RatingResponse(
    Guid Id,
    Guid AgreementId,
    Guid TaskId,
    Guid RaterId,
    string RaterName,
    Guid RateeId,
    string RateeName,
    string Direction,
    int OverallExperience,
    string? Comment,
    bool IsHidden,
    DateTimeOffset CreatedAt,
    RatingScoreResponse[] Scores);

public sealed record RatingModerationRequest(bool Hide, string? Reason);
