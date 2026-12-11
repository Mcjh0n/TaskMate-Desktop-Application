using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Reports;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1").RequireAuthorization();
        api.MapGet("/reports/mine", MineAsync);
        api.MapGet("/reports/{reportId:guid}", ShowAsync);
        api.MapPost("/reports/{reportId:guid}/statements", AddStatementAsync);
        api.MapPost("/reports/{reportId:guid}/evidence", UploadEvidenceAsync).DisableAntiforgery();
        api.MapGet("/reports/{reportId:guid}/evidence/{evidenceId:guid}", DownloadEvidenceAsync);
        api.MapPost("/tasks/{taskId:guid}/reports", ReportTaskAsync);
        api.MapPost("/tasks/{taskId:guid}/applications/{applicationId:guid}/reports", ReportApplicantAsync);
        api.MapPost("/agreements/{agreementId:guid}/reports", ReportAgreementAsync);
        api.MapPost("/users/{reportedUserId:guid}/reports", ReportProfileAsync);
        api.MapPost("/messages/{conversationId:guid}/messages/{messageId:guid}/report", ReportMessageAsync);

        var admin = endpoints.MapGroup("/api/v1/admin").RequireAuthorization();
        admin.MapGet("/reports", AdminListAsync);
        admin.MapPost("/reports/{reportId:guid}/decision", AdminDecisionAsync);
        return endpoints;
    }

    private static async Task<IResult> ReportTaskAsync(
        Guid taskId, CreateReportRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await CurrentVerifiedUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null) return Results.NotFound();
        var hasRelatedApplication = await db.TaskApplications.AnyAsync(
            item => item.TaskId == taskId && item.ApplicantId == user.Id, cancellationToken);
        if (task.Status != "approved" && task.PosterId != user.Id && !hasRelatedApplication)
            return Results.Forbid();
        return await CreateReportAsync(user, task.PosterId, task, null, null, request,
            db, settings.Value, notifications, cancellationToken);
    }

    private static async Task<IResult> ReportApplicantAsync(
        Guid taskId, Guid applicationId, CreateReportRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await CurrentVerifiedUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        var application = await db.TaskApplications.SingleOrDefaultAsync(
            item => item.Id == applicationId && item.TaskId == taskId, cancellationToken);
        if (task is null || application is null || task.PosterId != user.Id) return Results.NotFound();
        return await CreateReportAsync(user, application.ApplicantId, task, null, null, request,
            db, settings.Value, notifications, cancellationToken);
    }

    private static async Task<IResult> ReportAgreementAsync(
        Guid agreementId, CreateReportRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await CurrentVerifiedUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || (user.Id != agreement.PosterId && user.Id != agreement.StudentId)) return Results.Forbid();
        var targetId = user.Id == agreement.PosterId ? agreement.StudentId : agreement.PosterId;
        var task = await db.Tasks.SingleAsync(item => item.Id == agreement.TaskId, cancellationToken);
        return await CreateReportAsync(user, targetId, task, agreement, null, request,
            db, settings.Value, notifications, cancellationToken);
    }

    private static async Task<IResult> ReportProfileAsync(
        Guid reportedUserId, CreateReportRequest request, Guid? taskId, Guid? agreementId,
        ClaimsPrincipal principal, TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await CurrentVerifiedUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Forbid();
        var target = await db.Users.SingleOrDefaultAsync(item => item.Id == reportedUserId, cancellationToken);
        if (target is null || target.IsAdministrator || target.Id == user.Id) return Results.NotFound();

        TaskMateAgreement? agreement = null;
        if (agreementId is Guid requestedAgreementId)
        {
            agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == requestedAgreementId
                && (item.PosterId == user.Id || item.StudentId == user.Id)
                && (item.PosterId == target.Id || item.StudentId == target.Id), cancellationToken);
        }
        TaskPosting? task = null;
        if (taskId is Guid requestedTaskId)
        {
            task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == requestedTaskId, cancellationToken);
            var related = task is not null && (task.PosterId == target.Id
                && await db.TaskApplications.AnyAsync(item => item.TaskId == task.Id && item.ApplicantId == user.Id, cancellationToken)
                || task.PosterId == user.Id
                && await db.TaskApplications.AnyAsync(item => item.TaskId == task.Id && item.ApplicantId == target.Id, cancellationToken));
            if (!related) task = null;
        }
        if (agreement is null && task is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["report"] = ["You can report a person only when you share a related task or agreement."] });
        task ??= await db.Tasks.SingleOrDefaultAsync(item => item.Id == agreement!.TaskId, cancellationToken);
        return await CreateReportAsync(user, target.Id, task!, agreement, null, request,
            db, settings.Value, notifications, cancellationToken);
    }

    private static async Task<IResult> ReportMessageAsync(
        Guid conversationId, Guid messageId, CreateReportRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await CurrentVerifiedUserAsync(principal, db, cancellationToken);
        if (user is null || user.IsAdministrator) return Results.Forbid();
        var conversation = await db.Conversations.SingleOrDefaultAsync(item => item.Id == conversationId
            && (item.PosterId == user.Id || item.ApplicantId == user.Id), cancellationToken);
        var message = await db.ConversationMessages.SingleOrDefaultAsync(
            item => item.Id == messageId && item.ConversationId == conversationId, cancellationToken);
        if (conversation is null || message is null || message.SenderId == user.Id) return Results.NotFound();
        var task = await db.Tasks.SingleAsync(item => item.Id == conversation.TaskId, cancellationToken);
        return await CreateReportAsync(user, message.SenderId, task, null, message, request,
            db, settings.Value, notifications, cancellationToken);
    }

    private static async Task<IResult> CreateReportAsync(
        TaskMateUser reporter, Guid reportedUserId, TaskPosting task, TaskMateAgreement? agreement,
        ConversationMessage? reportedMessage, CreateReportRequest request, TaskMateDbContext db,
        TaskMateOptions settings, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        if (reportedUserId == reporter.Id || await db.Users.AnyAsync(item => item.Id == reportedUserId && item.IsAdministrator, cancellationToken))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["report"] = ["This report cannot be submitted."] });
        if (!settings.Reports.Types.TryGetValue(request.Type, out var type))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["Choose an available report type."] });
        var maxLength = Math.Clamp(settings.Reports.DescriptionMaxLength, 1, 10000);
        if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > maxLength)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["description"] = [$"Describe the concern in no more than {maxLength} characters."] });
        if (request.Type == "incomplete_work" && (agreement is null || agreement.Status != "agreed" || agreement.LockedAt is null))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["Incomplete work reports require a locked agreement."] });
        if (request.Type == "non_payment")
        {
            if (agreement is null || agreement.LockedAt is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["Non-payment reports require a locked agreement."] });
            var version = await db.AgreementVersions.SingleOrDefaultAsync(item => item.Id == agreement.CurrentVersionId, cancellationToken);
            var dueDate = version?.DueDate ?? DateOnly.FromDateTime(agreement.LockedAt.Value.UtcDateTime);
            if (DateOnly.FromDateTime(DateTime.UtcNow) < dueDate.AddDays(Math.Clamp(settings.Reports.NonPaymentWaitDays, 0, 365)))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["type"] = ["Wait until the configured payment follow-up period has passed before reporting non-payment."] });
        }

        var dailyLimit = Math.Clamp(settings.Reports.RateLimitPerDay, 1, 100);
        var startOfDay = DateTimeOffset.UtcNow.Date;
        if (await db.Reports.CountAsync(item => item.ReporterId == reporter.Id && item.CreatedAt >= startOfDay, cancellationToken) >= dailyLimit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["report"] = ["You have reached the daily report limit. Try again tomorrow."] });
        var duplicate = await db.Reports.AnyAsync(item => item.ReporterId == reporter.Id
            && item.ReportedUserId == reportedUserId && item.TaskId == task.Id && item.Type == request.Type
            && (item.Status == "open" || item.Status == "under_review"), cancellationToken);
        if (duplicate)
            return Results.Conflict(new { message = "You already have an open report of this type about this person and task." });

        var report = new TaskMateReport
        {
            Id = Guid.NewGuid(), ReporterId = reporter.Id, ReportedUserId = reportedUserId,
            TaskId = task.Id, AgreementId = agreement?.Id, ReportedMessageId = reportedMessage?.Id,
            Type = request.Type, Priority = type.Priority == "high" ? "high" : "normal",
            Description = request.Description.Trim(), Status = "open",
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
        };
        db.Reports.Add(report);
        await db.SaveChangesAsync(cancellationToken);

        if (reportedMessage is not null)
            await SnapshotContextAsync(report.Id, reportedMessage, reporter.Id, db, settings.Reports, cancellationToken);

        var admins = await db.Users.Where(item => item.IsAdministrator).Select(item => item.Id).ToArrayAsync(cancellationToken);
        foreach (var adminId in admins)
            await notifications.SendAsync(adminId, "report.filed", $"/admin/reports/{report.Id}",
                taskId: task.Id, agreementId: agreement?.Id, reportId: report.Id, cancellationToken: cancellationToken);
        return Results.Created($"/api/v1/reports/{report.Id}", new { report.Id, report.Status });
    }

    private static async Task SnapshotContextAsync(
        Guid reportId, ConversationMessage reportedMessage, Guid currentUserId,
        TaskMateDbContext db, ReportOptions settings, CancellationToken cancellationToken)
    {
        var count = Math.Clamp(settings.MessageContextCount, 1, 20);
        var context = await db.ConversationMessages.Where(item => item.ConversationId == reportedMessage.ConversationId
                && item.CreatedAt <= reportedMessage.CreatedAt)
            .OrderByDescending(item => item.CreatedAt).Take(count)
            .Join(db.Users, message => message.SenderId, sender => sender.Id,
                (message, sender) => new { Message = message, Sender = sender })
            .ToListAsync(cancellationToken);
        foreach (var item in context.OrderBy(pair => pair.Message.CreatedAt))
        {
            db.ReportMessageSnapshots.Add(new TaskMateReportMessageSnapshot
            {
                Id = Guid.NewGuid(), ReportId = reportId, MessageId = item.Message.Id,
                SenderId = item.Sender.Id,
                SenderDisplayName = item.Sender.AccountType == AccountType.Organization
                    ? item.Sender.OrganizationName ?? item.Sender.Name : item.Sender.Name,
                Body = item.Message.Body, SentAt = item.Message.CreatedAt,
                IsReportedMessage = item.Message.Id == reportedMessage.Id,
                CreatedAt = DateTimeOffset.UtcNow,
            });
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<IResult> MineAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();
        if (!user.IsAdministrator && user.VerificationStatus != VerificationStatus.Verified) return Results.Forbid();
        var reports = await db.Reports.Where(item => item.ReporterId == user.Id || item.ReportedUserId == user.Id)
            .OrderByDescending(item => item.CreatedAt).ToListAsync(cancellationToken);
        return Results.Ok(await SummariesAsync(reports, db, cancellationToken));
    }

    private static async Task<IResult> AdminListAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var admin = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var reports = await db.Reports.Where(item => item.Status == "open" || item.Status == "under_review")
            .OrderByDescending(item => item.Priority == "high").ThenBy(item => item.CreatedAt)
            .Take(100).ToListAsync(cancellationToken);
        return Results.Ok(await SummariesAsync(reports, db, cancellationToken));
    }

    private static async Task<IResult> ShowAsync(
        Guid reportId, ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        var report = await db.Reports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);
        if (report is null) return Results.NotFound();
        if (user is null || !CanAccess(report, user)) return Results.Forbid();
        return Results.Ok(await DetailsAsync(report, db, cancellationToken));
    }

    private static async Task<IResult> AddStatementAsync(
        Guid reportId, ReportStatementRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        var report = await db.Reports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);
        if (report is null) return Results.NotFound();
        if (user is null || user.IsAdministrator || !CanAccess(report, user)) return Results.Forbid();
        if (report.Status is not ("open" or "under_review"))
            return Results.Conflict(new { message = "This report is closed to additional statements." });
        var role = user.Id == report.ReporterId ? "reporter" : "respondent";
        if (role == "respondent" && settings.Value.Reports.Types.GetValueOrDefault(report.Type)?.RespondentCanReply != true)
            return Results.Forbid();
        var maxLength = Math.Clamp(settings.Value.Reports.StatementMaxLength, 1, 10000);
        if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Trim().Length > maxLength)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["body"] = [$"Enter a statement of no more than {maxLength} characters."] });

        var statement = new TaskMateReportStatement
        {
            Id = Guid.NewGuid(), ReportId = report.Id, UserId = user.Id, Role = role,
            Body = request.Body.Trim(), CreatedAt = DateTimeOffset.UtcNow,
        };
        db.ReportStatements.Add(statement);
        report.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        if (role == "respondent")
            await notifications.SendAsync(report.ReporterId, "report.reply", $"/reports/{report.Id}",
                taskId: report.TaskId, agreementId: report.AgreementId, reportId: report.Id,
                cancellationToken: cancellationToken);
        return Results.Created($"/api/v1/reports/{report.Id}", new { statement.Id, statement.Role, statement.CreatedAt });
    }

    private static async Task<IResult> UploadEvidenceAsync(
        Guid reportId, HttpRequest request, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, ReportEvidenceStorage storage, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        var report = await db.Reports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);
        if (report is null) return Results.NotFound();
        if (user is null || user.IsAdministrator || !CanAccess(report, user)) return Results.Forbid();
        if (report.Status is not ("open" or "under_review")) return Results.Conflict(new { message = "This report is closed to evidence uploads." });
        var form = await request.ReadFormAsync(cancellationToken);
        var files = form.Files;
        if (files.Count == 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["evidence"] = ["Choose at least one evidence file."] });
        var maxFiles = Math.Clamp(settings.Value.Reports.EvidenceMaxFiles, 1, 20);
        var existingCount = await db.ReportEvidence.CountAsync(item => item.ReportId == report.Id, cancellationToken);
        if (existingCount + files.Count > maxFiles)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["evidence"] = ["The evidence file limit for this report would be exceeded."] });

        var stored = new List<TaskMateReportEvidence>();
        try
        {
            foreach (var file in files) stored.Add(await storage.StoreAsync(report.Id, user.Id, file, cancellationToken));
            db.ReportEvidence.AddRange(stored);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(stored.Select(item => new ReportEvidenceResponse(
                item.Id, item.OriginalName, item.Mime, item.SizeBytes, user.Name, item.CreatedAt)));
        }
        catch (InvalidOperationException exception)
        {
            foreach (var item in stored) storage.DeleteStored(item.StoredPath, settings.Value.Reports.EvidencePath);
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["evidence"] = [exception.Message] });
        }
        catch
        {
            foreach (var item in stored) storage.DeleteStored(item.StoredPath, settings.Value.Reports.EvidencePath);
            throw;
        }
    }

    private static async Task<IResult> DownloadEvidenceAsync(
        Guid reportId, Guid evidenceId, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, ReportEvidenceStorage storage,
        CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        var report = await db.Reports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);
        if (report is null) return Results.NotFound();
        if (user is null || !CanAccess(report, user)) return Results.Forbid();
        var evidence = await db.ReportEvidence.SingleOrDefaultAsync(
            item => item.Id == evidenceId && item.ReportId == reportId, cancellationToken);
        if (evidence is null) return Results.NotFound();
        var path = storage.ResolvePath(evidence.StoredPath, settings.Value.Reports.EvidencePath);
        return File.Exists(path)
            ? Results.File(path, evidence.Mime, evidence.OriginalName)
            : Results.NotFound();
    }

    private static async Task<IResult> AdminDecisionAsync(
        Guid reportId, ReportDecisionRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var admin = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        if (!settings.Value.Reports.Decisions.ContainsKey(request.Decision)
            || !settings.Value.Reports.Outcomes.ContainsKey(request.Outcome))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["decision"] = ["Choose an available report decision and outcome."] });
        if (request.AdminNote?.Length > 3000 || request.ResolutionMessage?.Length > 3000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = ["Keep report notes to 3000 characters or fewer."] });
        var report = await db.Reports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);
        if (report is null) return Results.NotFound();
        report.Status = request.Decision == "resolve" ? "closed" : "under_review";
        report.Outcome = request.Outcome;
        report.AdminNote = Clean(request.AdminNote, 3000);
        report.ResolutionMessage = Clean(request.ResolutionMessage, 3000);
        report.ReviewedBy = admin.Id;
        report.ReviewedAt = DateTimeOffset.UtcNow;
        report.UpdatedAt = DateTimeOffset.UtcNow;
        if (request.Decision == "escalate")
        {
            report.EscalatedAt = DateTimeOffset.UtcNow;
            report.EscalatedBy = admin.Id;
            report.EscalationNote = report.AdminNote;
        }
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(report.ReporterId, "report.reply", $"/reports/{report.Id}",
            taskId: report.TaskId, agreementId: report.AgreementId, reportId: report.Id,
            cancellationToken: cancellationToken);
        if (report.ReportedUserId != report.ReporterId)
            await notifications.SendAsync(report.ReportedUserId, "report.reply", $"/reports/{report.Id}",
                taskId: report.TaskId, agreementId: report.AgreementId, reportId: report.Id,
                cancellationToken: cancellationToken);
        return Results.Ok(new { report.Id, report.Status, report.Outcome });
    }

    private static async Task<TaskMateUser?> CurrentVerifiedUserAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        return user is not null && !user.IsAdministrator && user.VerificationStatus == VerificationStatus.Verified ? user : null;
    }

    private static bool CanAccess(TaskMateReport report, TaskMateUser user) =>
        user.IsAdministrator || (user.VerificationStatus == VerificationStatus.Verified
            && (user.Id == report.ReporterId || user.Id == report.ReportedUserId));

    private static async Task<ReportSummaryResponse[]> SummariesAsync(
        List<TaskMateReport> reports, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var userIds = reports.Select(item => item.ReporterId).Concat(reports.Select(item => item.ReportedUserId)).Distinct().ToArray();
        var taskIds = reports.Select(item => item.TaskId).Distinct().ToArray();
        var names = await db.Users.Where(item => userIds.Contains(item.Id)).ToListAsync(cancellationToken);
        var people = names.ToDictionary(item => item.Id, DisplayName);
        var tasks = await db.Tasks.Where(item => taskIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Title, cancellationToken);
        return reports.Select(item => new ReportSummaryResponse(
            item.Id, item.TaskId, item.AgreementId, tasks.GetValueOrDefault(item.TaskId, "Task"), item.Type,
            item.Priority, item.Status, people.GetValueOrDefault(item.ReporterId, "Participant"),
            people.GetValueOrDefault(item.ReportedUserId, "Participant"), item.CreatedAt)).ToArray();
    }

    private static async Task<ReportDetailsResponse> DetailsAsync(
        TaskMateReport report, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var summary = (await SummariesAsync([report], db, cancellationToken))[0];
        var statements = await db.ReportStatements.Where(item => item.ReportId == report.Id)
            .OrderBy(item => item.CreatedAt).ToListAsync(cancellationToken);
        var statementUserIds = statements.Select(item => item.UserId).Distinct().ToArray();
        var statementUsers = (await db.Users.Where(item => statementUserIds.Contains(item.Id)).ToListAsync(cancellationToken))
            .ToDictionary(item => item.Id, DisplayName);
        var evidence = await db.ReportEvidence.Where(item => item.ReportId == report.Id)
            .OrderBy(item => item.CreatedAt).ToListAsync(cancellationToken);
        var uploaderIds = evidence.Select(item => item.UploadedBy).Distinct().ToArray();
        var uploaders = (await db.Users.Where(item => uploaderIds.Contains(item.Id)).ToListAsync(cancellationToken))
            .ToDictionary(item => item.Id, DisplayName);
        var snapshots = await db.ReportMessageSnapshots.Where(item => item.ReportId == report.Id)
            .OrderBy(item => item.SentAt).Select(item => new ReportMessageSnapshotResponse(
                item.Id, item.SenderDisplayName, item.Body, item.SentAt, item.IsReportedMessage))
            .ToArrayAsync(cancellationToken);
        return new ReportDetailsResponse(
            summary,
            report.Description,
            report.Outcome,
            report.ResolutionMessage,
            statements.Select(item => new ReportStatementResponse(item.Id, item.Role,
                statementUsers.GetValueOrDefault(item.UserId, "Participant"), item.Body, item.CreatedAt)).ToArray(),
            evidence.Select(item => new ReportEvidenceResponse(item.Id, item.OriginalName, item.Mime,
                item.SizeBytes, uploaders.GetValueOrDefault(item.UploadedBy, "Participant"), item.CreatedAt)).ToArray(),
            snapshots);
    }

    private static string DisplayName(TaskMateUser user) =>
        user.AccountType == AccountType.Organization ? user.OrganizationName ?? user.Name : user.Name;

    private static string? Clean(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, maxLength)];
}
