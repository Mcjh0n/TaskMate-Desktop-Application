namespace TaskMate.Contracts;

public sealed record AgreementVersionRequest(
    Guid? BasedOnVersionId,
    string Deliverables,
    string? Terms,
    decimal FinalAmount,
    DateOnly? StartDate,
    DateOnly DueDate,
    string PaymentArrangement,
    string? Comment);

public sealed record AgreementCancelRequest(string Reason);

public sealed record AgreementVersionResponse(
    Guid Id,
    int VersionNumber,
    Guid ProposedBy,
    string Deliverables,
    string Terms,
    decimal FinalAmount,
    DateOnly? StartDate,
    DateOnly? DueDate,
    string WorkMode,
    string? WorkplaceName,
    string? WorkplaceAddress,
    string PaymentArrangement,
    string? Comment,
    DateTimeOffset CreatedAt,
    Guid[] ConfirmedBy)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasAdditionalTerms => !string.IsNullOrWhiteSpace(Terms) && Terms != Deliverables;
}

public sealed record AgreementResponse(
    Guid Id,
    Guid TaskId,
    Guid ApplicationId,
    string TaskTitle,
    Guid PosterId,
    string PosterName,
    Guid StudentId,
    string StudentName,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LockedAt,
    DateTimeOffset? CancelledAt,
    Guid? CurrentVersionId,
    AgreementVersionResponse[] Versions,
    TaskCompletionResponse? Completion,
    PaymentEventResponse[] PaymentEvents)
{
    public AgreementDraftResponse? InitialDraft { get; init; }
    public bool AcceptsOptionalTerms { get; init; }
}

public sealed record AgreementDraftResponse(
    string Deliverables,
    string? Terms,
    decimal? FinalAmount,
    DateOnly? DueDate,
    string? PaymentArrangement)
{
    public static AgreementDraftResponse FromPosting(
        string description, string? deliverables, string? activities, decimal? amount,
        DateOnly? deadline, string? paymentTiming, string? paymentNote)
    {
        var work = string.IsNullOrWhiteSpace(deliverables) ? description : deliverables;
        var terms = string.Equals(activities, work, StringComparison.Ordinal) ? null : activities;
        var paymentParts = new[] { paymentTiming, paymentNote }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var payment = string.Join('\n', paymentParts);
        return new AgreementDraftResponse(work, terms, amount, deadline,
            string.IsNullOrWhiteSpace(payment) ? null : payment);
    }
}


public sealed record TaskCompletionResponse(DateTimeOffset? DeliveredAt, string? DeliveredNote, DateTimeOffset? CompletedAt, string? CompletionNote);
public sealed record PaymentEventResponse(Guid Id, Guid ActorId, string Event, decimal? Amount, DateOnly? PaidOn, string? Method, string? Note, DateTimeOffset CreatedAt);
public sealed record MarkDeliveredRequest(string? Note);
public sealed record RecordCompletionRequest(string? Note);
public sealed record MarkPaidRequest(decimal Amount, DateOnly PaidOn, string Method, string? Note);
public sealed record ConfirmReceivedRequest(decimal? Amount);
