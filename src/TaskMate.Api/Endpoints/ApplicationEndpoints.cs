using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class ApplicationEndpoints
{
    public static IEndpointRouteBuilder MapApplicationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/browse/tasks/{taskId:guid}/applications", ApplyAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/applications/mine", MineAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/applications/{applicationId:guid}/withdraw", WithdrawAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/tasks/{taskId:guid}/applications", ForTaskAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/tasks/{taskId:guid}/applications/{applicationId:guid}/accept", AcceptAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/tasks/{taskId:guid}/applications/{applicationId:guid}/decline", DeclineAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> ApplyAsync(
        Guid taskId, ApplyToTaskRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings, TaskMateNotifications notifications,
        CancellationToken cancellationToken)
    {
        var student = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (student is null || !TaskApiHelpers.CanApply(student)) return Results.Forbid();

        var limit = Math.Clamp(settings.Value.Applications.MessageMaxLength, 1, 3000);
        if (string.IsNullOrWhiteSpace(request.Message) || request.Message.Trim().Length > limit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["message"] = [$"Write a message of no more than {limit} characters."] });
        if (!request.CheckedVerificationBadge || !request.CheckedRatingSummary)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["posterChecks"] = ["Review the poster verification badge and rating summary before applying."] });
        if (request.ProposedAmount is < 0 or > 1_000_000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["proposedAmount"] = ["Enter a valid proposed amount."] });

        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.Status != "approved" || task.PosterId == student.Id)
            return Results.NotFound();
        if (await db.TaskApplications.AnyAsync(item => item.TaskId == taskId && item.ApplicantId == student.Id, cancellationToken))
            return Results.Conflict(new { message = "You have already applied to this task." });

        var application = new TaskMateApplication
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            ApplicantId = student.Id,
            Message = request.Message.Trim(),
            ProposedAmount = request.ProposedAmount,
            CheckedVerificationBadge = true,
            CheckedRatingSummary = true,
            Status = "pending",
            AppliedAt = DateTimeOffset.UtcNow,
        };
        db.TaskApplications.Add(application);
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(task.PosterId, "application.received", $"/tasks/{task.Id}",
            taskId: task.Id, applicationId: application.Id, cancellationToken: cancellationToken);

        return Results.Created($"/api/v1/applications/{application.Id}", new TaskApplicationResponse(
            application.Id, task.Id, task.Title, application.Status, application.Message,
            application.ProposedAmount, application.AppliedAt, student.Name));
    }

    private static async Task<IResult> MineAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var student = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (student is null || !TaskApiHelpers.CanApply(student)) return Results.Forbid();

        var applications = await db.TaskApplications
            .Include(item => item.Task)
            .Where(item => item.ApplicantId == student.Id)
            .OrderByDescending(item => item.AppliedAt)
            .Select(item => new TaskApplicationResponse(
                item.Id, item.TaskId, item.Task.Title, item.Status, item.Message,
                item.ProposedAmount, item.AppliedAt, student.Name))
            .ToListAsync(cancellationToken);
        return Results.Ok(applications);
    }

    private static async Task<IResult> WithdrawAsync(
        Guid applicationId, ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var student = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (student is null || !TaskApiHelpers.CanApply(student)) return Results.Forbid();
        var application = await db.TaskApplications.SingleOrDefaultAsync(item => item.Id == applicationId, cancellationToken);
        if (application is null || application.ApplicantId != student.Id) return Results.NotFound();
        if (application.Status != "pending")
            return Results.Conflict(new { message = "Only a pending application can be withdrawn." });

        application.Status = "withdrawn";
        application.RespondedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { application.Id, application.Status });
    }

    private static async Task<IResult> ForTaskAsync(
        Guid taskId, ClaimsPrincipal principal, TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var poster = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (poster is null) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.PosterId != poster.Id) return Results.NotFound();

        var applications = await db.TaskApplications
            .Include(item => item.Applicant)
            .Where(item => item.TaskId == taskId)
            .OrderByDescending(item => item.AppliedAt)
            .Select(item => new TaskApplicationResponse(
                item.Id, item.TaskId, task.Title, item.Status, item.Message,
                item.ProposedAmount, item.AppliedAt, item.Applicant.Name))
            .ToListAsync(cancellationToken);
        return Results.Ok(applications);
    }

    private static async Task<IResult> AcceptAsync(
        Guid taskId, Guid applicationId, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, TaskMateNotifications notifications,
        CancellationToken cancellationToken)
    {
        var poster = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (poster is null || !TaskApiHelpers.CanPost(poster, settings.Value)) return Results.Forbid();

        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        var application = await db.TaskApplications.SingleOrDefaultAsync(
            item => item.Id == applicationId && item.TaskId == taskId, cancellationToken);
        if (task is null || task.PosterId != poster.Id || application is null) return Results.NotFound();
        if (task.Status != "approved" || task.AcceptedApplicationId is not null || application.Status != "pending")
            return Results.Conflict(new { message = "This application cannot be accepted now." });
        if (await db.Agreements.AnyAsync(item => item.TaskId == task.Id && item.Status == "negotiating", cancellationToken))
            return Results.Conflict(new { message = "Another agreement is already being negotiated for this task." });

        var agreement = new TaskMateAgreement
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            ApplicationId = application.Id,
            PosterId = task.PosterId,
            StudentId = application.ApplicantId,
            Status = "negotiating",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Agreements.Add(agreement);
        db.Conversations.Add(new Conversation
        {
            Id = Guid.NewGuid(),
            ApplicationId = application.Id,
            TaskId = task.Id,
            PosterId = task.PosterId,
            ApplicantId = application.ApplicantId,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        application.Status = "accepted";
        application.RespondedAt = DateTimeOffset.UtcNow;
        task.AcceptedApplicationId = application.Id;
        task.Status = "assigned";
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(application.ApplicantId, "application.accepted", $"/agreements/{agreement.Id}",
            taskId: task.Id, agreementId: agreement.Id, applicationId: application.Id, cancellationToken: cancellationToken);

        return Results.Created($"/api/v1/agreements/{agreement.Id}", new { agreement.Id, agreement.Status });
    }

    private static async Task<IResult> DeclineAsync(
        Guid taskId, Guid applicationId, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var poster = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (poster is null) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        var application = await db.TaskApplications.SingleOrDefaultAsync(
            item => item.Id == applicationId && item.TaskId == taskId, cancellationToken);
        if (task is null || task.PosterId != poster.Id || application is null) return Results.NotFound();
        if (application.Status != "pending")
            return Results.Conflict(new { message = "Only a pending application can be declined." });

        application.Status = "declined";
        application.RespondedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(application.ApplicantId, "application.declined", $"/applications/{application.Id}",
            taskId: task.Id, applicationId: application.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { application.Id, application.Status });
    }
}

