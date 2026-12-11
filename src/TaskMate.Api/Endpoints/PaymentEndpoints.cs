using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/completion/delivered", MarkDeliveredAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/completion/complete", CompleteAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/payments/mark-paid", MarkPaidAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/payments/confirm-received", ConfirmReceivedAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/payments/not-received", NotReceivedAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> MarkDeliveredAsync(
        Guid agreementId, MarkDeliveredRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.Id != agreement.StudentId || user.IsAdministrator) return Results.Forbid();
        if (agreement.Status != "agreed" || agreement.LockedAt is null) return Results.Conflict(new { message = "Work can be marked delivered after the agreement is locked." });
        var task = await db.Tasks.SingleAsync(item => item.Id == agreement.TaskId, cancellationToken);
        if (task.Status != "in_progress") return Results.Conflict(new { message = "The task is not in progress." });
        var completion = await db.TaskCompletions.SingleOrDefaultAsync(item => item.AgreementId == agreementId, cancellationToken);
        if (completion is null)
        {
            completion = new TaskCompletion { Id = Guid.NewGuid(), AgreementId = agreementId };
            db.TaskCompletions.Add(completion);
        }
        if (completion.DeliveredAt is not null) return Results.Conflict(new { message = "Work has already been marked delivered." });
        completion.DeliveredAt = DateTimeOffset.UtcNow;
        completion.DeliveredNote = Limit(request.Note, 1000);
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(agreement.PosterId, "completion.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { completion.DeliveredAt });
    }

    private static async Task<IResult> CompleteAsync(
        Guid agreementId, RecordCompletionRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.Id != agreement.PosterId || user.IsAdministrator) return Results.Forbid();
        if (agreement.Status != "agreed" || agreement.LockedAt is null) return Results.Conflict(new { message = "Completion can be recorded after the agreement is locked." });
        var task = await db.Tasks.SingleAsync(item => item.Id == agreement.TaskId, cancellationToken);
        if (task.Status != "in_progress") return Results.Conflict(new { message = "The task is not in progress." });
        var completion = await db.TaskCompletions.SingleOrDefaultAsync(item => item.AgreementId == agreementId, cancellationToken);
        if (completion is null)
        {
            completion = new TaskCompletion { Id = Guid.NewGuid(), AgreementId = agreementId };
            db.TaskCompletions.Add(completion);
        }
        if (completion.CompletedAt is not null) return Results.Conflict(new { message = "This task is already marked complete." });
        completion.CompletedAt = DateTimeOffset.UtcNow;
        completion.CompletedBy = user.Id;
        completion.CompletionNote = Limit(request.Note, 1000);
        task.Status = "completed";
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(agreement.StudentId, "completion.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { completion.CompletedAt, task.Status });
    }

    private static async Task<IResult> MarkPaidAsync(
        Guid agreementId, MarkPaidRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings, TaskMateNotifications notifications,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.Id != agreement.PosterId || user.IsAdministrator) return Results.Forbid();
        if (agreement.Status != "agreed" || agreement.LockedAt is null) return Results.Conflict(new { message = "Payment status can be recorded after the agreement is locked." });
        var task = await db.Tasks.SingleAsync(item => item.Id == agreement.TaskId, cancellationToken);
        if (task.Status is not ("in_progress" or "completed")) return Results.Conflict(new { message = "The task is not ready for payment status." });
        if (request.Amount < 0 || request.Amount > 1_000_000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["Enter a valid amount."] });
        if (!settings.Value.PaymentMethods.ContainsKey(request.Method))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["method"] = ["Choose an available payment method."] });
        if (await IsSettledAsync(agreement, db, cancellationToken))
            return Results.Conflict(new { message = "The agreed amount has already been confirmed received." });

        db.PaymentEvents.Add(new PaymentEvent
        {
            Id = Guid.NewGuid(),
            AgreementId = agreement.Id,
            ActorId = user.Id,
            Event = "marked_paid",
            Amount = request.Amount,
            PaidOn = request.PaidOn,
            Method = request.Method,
            Note = Limit(request.Note, 1000),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(agreement.StudentId, "payment.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { status = "marked_paid", request.Amount, request.PaidOn, request.Method });
    }

    private static async Task<IResult> ConfirmReceivedAsync(
        Guid agreementId, ConfirmReceivedRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.Id != agreement.StudentId || user.IsAdministrator) return Results.Forbid();
        if (agreement.Status != "agreed" || agreement.LockedAt is null) return Results.Conflict(new { message = "Payment response is available after the agreement is locked." });
        if (!await LatestEventIsMarkedAsync(agreementId, db, cancellationToken))
            return Results.Conflict(new { message = "The poster must record payment before you can respond." });
        if (await IsSettledAsync(agreement, db, cancellationToken))
            return Results.Conflict(new { message = "The agreed amount has already been confirmed received." });
        if (request.Amount is < 0 or > 1_000_000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["Enter a valid amount."] });

        db.PaymentEvents.Add(new PaymentEvent
        {
            Id = Guid.NewGuid(),
            AgreementId = agreement.Id,
            ActorId = user.Id,
            Event = "confirmed_received",
            Amount = request.Amount,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(agreement.PosterId, "payment.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { status = "confirmed_received", request.Amount });
    }

    private static async Task<IResult> NotReceivedAsync(
        Guid agreementId, ClaimsPrincipal principal, TaskMateDbContext db,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.Id != agreement.StudentId || user.IsAdministrator) return Results.Forbid();
        if (agreement.Status != "agreed" || agreement.LockedAt is null) return Results.Conflict(new { message = "Payment response is available after the agreement is locked." });
        if (!await LatestEventIsMarkedAsync(agreementId, db, cancellationToken))
            return Results.Conflict(new { message = "The poster must record payment before you can respond." });
        if (await IsSettledAsync(agreement, db, cancellationToken))
            return Results.Conflict(new { message = "The agreed amount has already been confirmed received." });

        db.PaymentEvents.Add(new PaymentEvent
        {
            Id = Guid.NewGuid(),
            AgreementId = agreement.Id,
            ActorId = user.Id,
            Event = "reported_not_received",
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        await notifications.SendAsync(agreement.PosterId, "payment.updated", $"/agreements/{agreement.Id}",
            taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        return Results.Ok(new { status = "reported_not_received" });
    }

    private static async Task<bool> LatestEventIsMarkedAsync(
        Guid agreementId, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var latest = await db.PaymentEvents.Where(item => item.AgreementId == agreementId)
            .OrderByDescending(item => item.CreatedAt).Select(item => item.Event)
            .FirstOrDefaultAsync(cancellationToken);
        return latest == "marked_paid";
    }

    private static async Task<bool> IsSettledAsync(
        TaskMateAgreement agreement, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var version = await db.AgreementVersions.SingleOrDefaultAsync(
            item => item.Id == agreement.CurrentVersionId, cancellationToken);
        var latest = await db.PaymentEvents.Where(item => item.AgreementId == agreement.Id)
            .OrderByDescending(item => item.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return version is not null && latest?.Event == "confirmed_received"
            && latest.Amount == version.FinalAmount;
    }

    private static string? Limit(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];
}
