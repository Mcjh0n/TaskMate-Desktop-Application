using TaskMate.Domain.Access;

namespace TaskMate.Application.Configuration;

public sealed class TaskMateOptions
{
    public const string SectionName = "TaskMate";
    public bool RequireInstitutionalEmail { get; init; }
    public bool StudentsCanPost { get; init; } = true;
    public string[] InstitutionalEmailDomains { get; init; } = [];
    public Dictionary<string, string> UserTypes { get; init; } = [];
    public string[] StudentPrograms { get; init; } = [];
    public Dictionary<string, string> FacultyDepartments { get; init; } = [];
    public Dictionary<string, string> Categories { get; init; } = [];
    public Dictionary<string, string> WorkModes { get; init; } = [];
    public Dictionary<string, string> WorkTypes { get; init; } = [];
    public Dictionary<string, string> PayTimings { get; init; } = [];
    public Dictionary<string, string> PaymentMethods { get; init; } = [];
    public Dictionary<string, string> DaysOfWeek { get; init; } = [];
    public StudentVerificationOptions StudentVerification { get; init; } = new();
    public ClassScheduleOptions ClassSchedule { get; init; } = new();
    public BrowseOptions Browse { get; init; } = new();
    public ApplicationOptions Applications { get; init; } = new();
    public AgreementOptions Agreement { get; init; } = new();
    public NotificationOptions Notifications { get; init; } = new();
    public MessageOptions Messages { get; init; } = new();
    public RatingOptions Ratings { get; init; } = new();
    public ReportOptions Reports { get; init; } = new();
    public int SessionHours { get; init; } = 12;

    public TaskMateAccessRules ToAccessRules() =>
        new(StudentsCanPost, StudentVerification.UnverifiedStudentsCanBrowse);
}

public sealed class StudentVerificationOptions
{
    public bool AutoVerifyInstitutionalEmail { get; init; } = true;
    public bool UnverifiedStudentsCanBrowse { get; init; } = true;
    public int CodeExpiryMinutes { get; init; } = 15;
    public int CodeMaxAttempts { get; init; } = 5;
}

public sealed class ClassScheduleOptions
{
    public int MaxBlocks { get; init; } = 25;
}

public sealed class BrowseOptions
{
    public int PerPage { get; init; } = 12;
}

public sealed class ApplicationOptions
{
    public int MessageMaxLength { get; init; } = 1000;
}

public sealed class AgreementOptions
{
    public int TermsMaxLength { get; init; } = 3000;
}

public sealed class NotificationOptions
{
    public int PollSeconds { get; init; } = 15;
    public int PerPage { get; init; } = 20;
    public int? RetentionDays { get; init; }
}

public sealed class MessageOptions
{
    public int MaxLength { get; init; } = 1000;
    public int RateLimitPerMinute { get; init; } = 10;
}

public sealed class RatingOptions
{
    public Dictionary<string, Dictionary<string, string>> Dimensions { get; init; } = [];
    public int WindowDays { get; init; } = 30;
    public string Visibility { get; init; } = "after_both";
    public int MinCountForAverage { get; init; } = 3;
    public int CommentMaxLength { get; init; } = 1000;
}

public sealed class ReportOptions
{
    public Dictionary<string, ReportTypeOptions> Types { get; init; } = [];
    public Dictionary<string, string> Decisions { get; init; } = [];
    public Dictionary<string, string> Outcomes { get; init; } = [];
    public int RateLimitPerDay { get; init; } = 5;
    public int DescriptionMaxLength { get; init; } = 3000;
    public int EvidenceMaxFiles { get; init; } = 5;
    public long EvidenceMaxBytes { get; init; } = 5_242_880;
    public string[] EvidenceExtensions { get; init; } = ["jpg", "jpeg", "png", "pdf"];
    public int NonPaymentWaitDays { get; init; } = 3;
    public int StatementMaxLength { get; init; } = 3000;
    public int MessageContextCount { get; init; } = 5;
    public string? EvidencePath { get; init; }
}

public sealed class ReportTypeOptions
{
    public string Label { get; init; } = string.Empty;
    public string Priority { get; init; } = "normal";
    public bool RespondentCanReply { get; init; }
}

public sealed class EmailDeliveryOptions
{
    public const string SectionName = "EmailDelivery";
    public string? Host { get; init; }
    public int Port { get; init; } = 587;
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string FromAddress { get; init; } = "noreply@taskmate.local";
    public string FromName { get; init; } = "TaskMate";
    public bool EnableSsl { get; init; } = true;
}

