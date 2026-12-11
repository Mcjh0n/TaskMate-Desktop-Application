namespace TaskMate.Contracts;

public sealed record CreateReportRequest(string Type, string Description);
public sealed record ReportStatementRequest(string Body);
public sealed record ReportDecisionRequest(string Decision, string Outcome, string? AdminNote, string? ResolutionMessage);

public sealed record ReportSummaryResponse(
    Guid Id,
    Guid TaskId,
    Guid? AgreementId,
    string TaskTitle,
    string Type,
    string Priority,
    string Status,
    string ReporterName,
    string ReportedUserName,
    DateTimeOffset CreatedAt);

public sealed record ReportStatementResponse(Guid Id, string Role, string UserName, string Body, DateTimeOffset CreatedAt);
public sealed record ReportEvidenceResponse(Guid Id, string OriginalName, string Mime, long SizeBytes, string UploaderName, DateTimeOffset CreatedAt);
public sealed record ReportMessageSnapshotResponse(Guid Id, string SenderDisplayName, string Body, DateTimeOffset SentAt, bool IsReportedMessage);
public sealed record ReportDetailsResponse(
    ReportSummaryResponse Report,
    string Description,
    string? Outcome,
    string? ResolutionMessage,
    ReportStatementResponse[] Statements,
    ReportEvidenceResponse[] Evidence,
    ReportMessageSnapshotResponse[] MessageSnapshots);
