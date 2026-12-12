using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class AgreementEndpoints
{
    public static IEndpointRouteBuilder MapAgreementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/agreements/mine", MineAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/agreements/{agreementId:guid}", ShowAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/versions", ProposeVersionAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/versions/{versionId:guid}/confirm", ConfirmAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/cancel", CancelAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> MineAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();
        var agreements = await db.Agreements
            .Include(item => item.Versions)
            .Where(item => item.PosterId == user.Id || item.StudentId == user.Id)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        var output = new List<AgreementResponse>();
        foreach (var agreement in agreements)
            output.Add(await ToResponseAsync(agreement, db, cancellationToken));
        return Results.Ok(output);
    }

    private static async Task<IResult> ShowAsync(
        Guid agreementId, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || (user.Id != agreement.PosterId && user.Id != agreement.StudentId && !user.IsAdministrator))
            return Results.Forbid();
        return Results.Ok(await ToResponseAsync(agreement, db, cancellationToken,
            draftOptions: user.IsAdministrator ? null : settings.Value));
    }

    private static async Task<IResult> ProposeVersionAsync(
        Guid agreementId, AgreementVersionRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings, TaskMateNotifications notifications,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.Include(item => item.Versions)
            .SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.IsAdministrator
            || (user.Id != agreement.PosterId && user.Id != agreement.StudentId)
            || user.VerificationStatus != Domain.Access.VerificationStatus.Verified)
            return Results.Forbid();
        if (agreement.Status != "negotiating")
            return Results.Conflict(new { message = "Only a negotiating agreement can be revised." });
        if (request.BasedOnVersionId != agreement.CurrentVersionId)
            return Results.Conflict(new { message = "The agreement changed while you were viewing it. Reload and try again." });

        var termLimit = Math.Clamp(settings.Value.Agreement.TermsMaxLength, 1, 10000);
        if (string.IsNullOrWhiteSpace(request.Deliverables) || request.Deliverables.Trim().Length > termLimit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["deliverables"] = [$"Enter deliverables in {termLimit} characters or fewer."] });
        var terms = request.Terms?.Trim() ?? string.Empty;
        if (terms.Length > termLimit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["terms"] = [$"Keep additional terms to {termLimit} characters or fewer."] });
        if (request.FinalAmount < 0 || request.FinalAmount > 1_000_000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["finalAmount"] = ["Enter a valid final amount."] });
        if (request.StartDate is not null && request.DueDate < request.StartDate)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["dueDate"] = ["The due date must be on or after the start date."] });
        if (string.IsNullOrWhiteSpace(request.PaymentArrangement) || request.PaymentArrangement.Length > 500)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["paymentArrangement"] = ["Enter when payment is due in 500 characters or fewer."] });

        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == agreement.TaskId, cancellationToken);
        if (task is null) return Results.NotFound();
        var version = new AgreementVersion
        {
            Id = Guid.NewGuid(),
            AgreementId = agreement.Id,
            VersionNumber = agreement.Versions.Count == 0 ? 1 : agreement.Versions.Max(item => item.VersionNumber) + 1,
            ProposedBy = user.Id,
            Deliverables = request.Deliverables.Trim(),
            Terms = terms,
            FinalAmount = request.FinalAmount,
            StartDate = request.StartDate,
            DueDate = request.DueDate,
            WorkMode = task.WorkMode,
            WorkplaceName = task.WorkplaceName,
            WorkplaceAddress = task.WorkplaceAddress,
            PaymentArrangement = request.PaymentArrangement.Trim(),
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.AgreementVersions.Add(version);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        agreement.CurrentVersionId = version.Id;
        db.AgreementConfirmations.Add(new AgreementConfirmation
        {
            Id = Guid.NewGuid(),
            AgreementVersionId = version.Id,
            UserId = user.Id,
            ConfirmedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var recipientId = user.Id == agreement.PosterId ? agreement.StudentId : agreement.PosterId;
        await notifications.SendAsync(recipientId, "agreement.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, applicationId: agreement.ApplicationId,
            cancellationToken: cancellationToken);
        return Results.Created($"/api/v1/agreements/{agreement.Id}", await ToResponseAsync(agreement, db, cancellationToken));
    }

    private static async Task<IResult> ConfirmAsync(
        Guid agreementId, Guid versionId, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.IsAdministrator
            || (user.Id != agreement.PosterId && user.Id != agreement.StudentId)
            || user.VerificationStatus != Domain.Access.VerificationStatus.Verified)
            return Results.Forbid();
        if (agreement.Status != "negotiating" || agreement.CurrentVersionId != versionId)
            return Results.Conflict(new { message = "Only the current version of a negotiating agreement can be confirmed." });

        var exists = await db.AgreementConfirmations.AnyAsync(
            item => item.AgreementVersionId == versionId && item.UserId == user.Id,
            cancellationToken);
        if (!exists)
        {
            db.AgreementConfirmations.Add(new AgreementConfirmation
            {
                Id = Guid.NewGuid(),
                AgreementVersionId = versionId,
                UserId = user.Id,
                ConfirmedAt = DateTimeOffset.UtcNow,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        if (!exists)
        {
            var recipientId = user.Id == agreement.PosterId ? agreement.StudentId : agreement.PosterId;
            await notifications.SendAsync(recipientId, "agreement.updated", $"/agreements/{agreement.Id}",
                taskId: agreement.TaskId, agreementId: agreement.Id, applicationId: agreement.ApplicationId,
                cancellationToken: cancellationToken);
        }
        var confirmations = await db.AgreementConfirmations
            .Where(item => item.AgreementVersionId == versionId)
            .Select(item => item.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (confirmations.Contains(agreement.PosterId) && confirmations.Contains(agreement.StudentId))
        {
            var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == agreement.TaskId, cancellationToken);
            if (task is null || task.Status != "assigned")
                return Results.Conflict(new { message = "The task is no longer ready to lock this agreement." });

            agreement.Status = "agreed";
            agreement.LockedAt = DateTimeOffset.UtcNow;
            task.Status = "in_progress";
            var remaining = await db.TaskApplications.Where(item =>
                    item.TaskId == task.Id && item.Id != agreement.ApplicationId && item.Status == "pending")
                .ToListAsync(cancellationToken);
            foreach (var application in remaining)
            {
                application.Status = "declined";
                application.RespondedAt = DateTimeOffset.UtcNow;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return Results.Ok(await ToResponseAsync(
            await db.Agreements.Include(item => item.Versions)
                .SingleAsync(item => item.Id == agreementId, cancellationToken),
            db,
            cancellationToken));
    }

    private static async Task<IResult> CancelAsync(
        Guid agreementId, AgreementCancelRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.IsAdministrator
            || (user.Id != agreement.PosterId && user.Id != agreement.StudentId))
            return Results.Forbid();
        if (agreement.Status != "negotiating")
            return Results.Conflict(new { message = "Only a negotiating agreement can be cancelled." });
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Enter a cancellation reason of no more than 1000 characters."] });

        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == agreement.TaskId, cancellationToken);
        var application = await db.TaskApplications.SingleOrDefaultAsync(item => item.Id == agreement.ApplicationId, cancellationToken);
        if (task is null || application is null) return Results.NotFound();

        agreement.Status = "cancelled";
        agreement.CancelledAt = DateTimeOffset.UtcNow;
        agreement.CancellationReason = request.Reason.Trim();
        application.Status = "cancelled";
        application.RespondedAt = DateTimeOffset.UtcNow;
        task.Status = "approved";
        task.AcceptedApplicationId = null;
        await db.SaveChangesAsync(cancellationToken);
        var recipientId = user.Id == agreement.PosterId ? agreement.StudentId : agreement.PosterId;
        await notifications.SendAsync(recipientId, "agreement.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, applicationId: agreement.ApplicationId,
            cancellationToken: cancellationToken);
        return Results.Ok(new { agreement.Id, agreement.Status, TaskStatus = task.Status });
    }

    private static async Task<TaskCompletionResponse?> CompletionResponseAsync(
        Guid agreementId, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var completion = await db.TaskCompletions.SingleOrDefaultAsync(
            item => item.AgreementId == agreementId, cancellationToken);
        return completion is null
            ? null
            : new TaskCompletionResponse(
                completion.DeliveredAt,
                completion.DeliveredNote,
                completion.CompletedAt,
                completion.CompletionNote);
    }

    private static async Task<PaymentEventResponse[]> PaymentResponsesAsync(
        Guid agreementId, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        return await db.PaymentEvents
            .Where(item => item.AgreementId == agreementId)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new PaymentEventResponse(
                item.Id, item.ActorId, item.Event, item.Amount, item.PaidOn,
                item.Method, item.Note, item.CreatedAt))
            .ToArrayAsync(cancellationToken);
    }
    private static async Task<AgreementResponse> ToResponseAsync(
        TaskMateAgreement agreement, TaskMateDbContext db, CancellationToken cancellationToken,
        TaskMateOptions? draftOptions = null)
    {
        var task = await db.Tasks.SingleAsync(item => item.Id == agreement.TaskId, cancellationToken);
        var poster = await db.Users.SingleAsync(item => item.Id == agreement.PosterId, cancellationToken);
        var student = await db.Users.SingleAsync(item => item.Id == agreement.StudentId, cancellationToken);
        var versions = agreement.Versions.OrderBy(item => item.VersionNumber).ToList();
        var ids = versions.Select(item => item.Id).ToArray();
        var confirmations = await db.AgreementConfirmations
            .Where(item => ids.Contains(item.AgreementVersionId))
            .ToListAsync(cancellationToken);
        var mapped = versions.Select(version => new AgreementVersionResponse(
            version.Id,
            version.VersionNumber,
            version.ProposedBy,
            version.Deliverables,
            version.Terms,
            version.FinalAmount,
            version.StartDate,
            version.DueDate,
            version.WorkMode,
            version.WorkplaceName,
            version.WorkplaceAddress,
            version.PaymentArrangement,
            version.Comment,
            version.CreatedAt,
            confirmations.Where(item => item.AgreementVersionId == version.Id)
                .Select(item => item.UserId).Distinct().ToArray()))
            .ToArray();

        return new AgreementResponse(
            agreement.Id,
            agreement.TaskId,
            agreement.ApplicationId,
            task.Title,
            poster.Id,
            poster.AccountType == Domain.Access.AccountType.Organization ? poster.OrganizationName ?? poster.Name : poster.Name,
            student.Id,
            student.Name,
            agreement.Status,
            agreement.CreatedAt,
            agreement.LockedAt,
            agreement.CancelledAt,
            agreement.CurrentVersionId,
            mapped,
            await CompletionResponseAsync(agreement.Id, db, cancellationToken),
            await PaymentResponsesAsync(agreement.Id, db, cancellationToken))
        {
            AcceptsOptionalTerms = true,
            InitialDraft = draftOptions is not null && agreement.Status == "negotiating" && agreement.CurrentVersionId is null
                ? await BuildInitialDraftAsync(agreement, task, draftOptions, db, cancellationToken)
                : null,
        };
    }

    private static async Task<AgreementDraftResponse> BuildInitialDraftAsync(
        TaskMateAgreement agreement, TaskPosting task, TaskMateOptions options,
        TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var amount = task.Budget;
        if (task.IsBudgetToBeDiscussed)
        {
            amount = await db.TaskApplications
                .Where(item => item.Id == agreement.ApplicationId)
                .Select(item => item.ProposedAmount)
                .SingleOrDefaultAsync(cancellationToken);
        }

        var timing = !task.IsPayTimingToBeDiscussed && task.PayTiming is { } key
            ? options.PayTimings.GetValueOrDefault(key) : null;
        return AgreementDraftResponse.FromPosting(task.Description, task.Deliverables, task.RequiredActivities,
            amount, task.Deadline, timing, task.PayTimingNote);
    }
}


