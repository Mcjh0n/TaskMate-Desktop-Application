using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Moderation.Tests;

public sealed class ModerationWorkflowTests(ModerationApiFixture fixture) : IClassFixture<ModerationApiFixture>
{
    private const string ReviewAlert = "task.reviewed";

    [PostgresFact]
    public async Task Admin_verifies_pending_faculty_account_and_status_is_persisted()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff, VerificationStatus.Pending);

        var queue = await ReadAsync<QueueItem[]>(admin, "api/v1/admin/users");
        Assert.Contains(queue, row => row.Id == faculty.UserId);
        await VerifyAsync(admin, faculty);

        await using var db = fixture.OpenDatabase();
        var account = await db.Users.SingleAsync(user => user.Id == faculty.UserId);
        Assert.Equal(VerificationStatus.Verified, account.VerificationStatus);
        queue = await ReadAsync<QueueItem[]>(admin, "api/v1/admin/users");
        Assert.DoesNotContain(queue, row => row.Id == faculty.UserId);
    }

    [PostgresFact]
    public async Task Same_faculty_can_submit_after_verification_and_task_stays_out_of_student_browse()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff, VerificationStatus.Pending);
        using var student = await fixture.CreateSessionAsync(AccountType.Student);
        var request = SampleTask();

        using var forbidden = await faculty.Api.PostAsJsonAsync("api/v1/tasks", request);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        await using (var db = fixture.OpenDatabase())
            Assert.False(await db.Tasks.AnyAsync(task => task.PosterId == faculty.UserId));

        await VerifyAsync(admin, faculty);
        var taskId = await SubmitAsync(faculty, request);

        await using var saved = fixture.OpenDatabase();
        var task = await saved.Tasks.SingleAsync(task => task.Id == taskId);
        Assert.Equal(faculty.UserId, task.PosterId);
        Assert.Equal("pending_review", task.Status);
        var queue = await ReadAsync<QueueItem[]>(admin, "api/v1/admin/tasks");
        Assert.Contains(queue, row => row.Id == taskId);
        var browse = await BrowseAsync(student, request.Title);
        Assert.DoesNotContain(browse, row => row.Id == taskId);
    }

    [PostgresFact]
    public async Task Approval_saves_task_and_history_together_and_publishes_to_browse()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff);
        using var student = await fixture.CreateSessionAsync(AccountType.Student);
        var request = SampleTask();
        var taskId = await SubmitAsync(faculty, request);
        const string note = "Synthetic approval reason";

        using var response = await DecideAsync(admin, taskId, "approve", note, 1);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var db = fixture.OpenDatabase();
        var task = await db.Tasks.SingleAsync(task => task.Id == taskId);
        var decision = await db.TaskReviewDecisions.SingleAsync(review => review.TaskId == taskId);
        Assert.Equal("approved", task.Status);
        Assert.Equal("approve", decision.Decision);
        Assert.Equal(1, decision.SubmissionRevision);
        Assert.Equal(admin.UserId, decision.ReviewerId);
        Assert.Equal(admin.UserId, task.ReviewedBy);
        Assert.Equal(task.ReviewedAt, decision.ReviewedAt);
        Assert.Equal(note, task.ReviewNote);
        Assert.Equal(note, decision.Note);

        var reviewed = await ReadAsync<QueueItem[]>(admin, "api/v1/admin/tasks?reviewed=true");
        Assert.Contains(reviewed, row => row.Id == taskId);
        var details = await ReadAsync<TaskDetailResponse>(admin, $"api/v1/admin/tasks/{taskId}");
        Assert.Equal("Demo Administrator", Assert.Single(details.ReviewHistory).ReviewerName);
        Assert.Equal(note, details.ReviewHistory[0].Note);
        Assert.Contains(await BrowseAsync(student, request.Title), row => row.Id == taskId);
        var publicDetails = await ReadAsync<TaskDetailResponse>(student, $"api/v1/browse/tasks/{taskId}");
        Assert.Empty(publicDetails.ReviewHistory);
        Assert.Null(publicDetails.ReviewNote);
        Assert.Null(publicDetails.SubmissionRevision);
        using var forbidden = await student.Api.GetAsync($"api/v1/admin/tasks/{taskId}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [PostgresFact]
    public async Task Decision_requiring_a_reason_does_not_change_a_pending_task()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff);
        var taskId = await SubmitAsync(faculty, SampleTask());

        foreach (var decision in new[] { "reject", "request_changes" })
        {
            using var response = await DecideAsync(admin, taskId, decision, "   ", 1);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("Add a brief reason", await response.Content.ReadAsStringAsync());
        }

        await AssertNoModerationAsync(taskId);
    }

    [PostgresFact]
    public async Task History_insert_failure_rolls_back_the_task_update_and_keeps_task_out_of_browse()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff);
        using var student = await fixture.CreateSessionAsync(AccountType.Student);
        var request = SampleTask();
        var taskId = await SubmitAsync(faculty, request);

        // The database can update the task, but PostgreSQL rejects the history row for this fixture.
        var constraint = $"ALTER TABLE \"TaskReviewDecisions\" ADD CONSTRAINT \"test_{taskId:N}\" CHECK (\"TaskId\" <> '{taskId:D}'::uuid)";
        await using (var db = fixture.OpenDatabase())
            await db.Database.ExecuteSqlRawAsync(constraint);

        using var response = await DecideAsync(admin, taskId, "approve", null, 1);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("The review could not be confirmed.", await response.Content.ReadAsStringAsync());

        await AssertNoModerationAsync(taskId);
        Assert.DoesNotContain(await BrowseAsync(student, request.Title), row => row.Id == taskId);
    }

    [PostgresFact]
    public async Task Resubmission_keeps_history_and_rejects_a_decision_for_the_previous_revision()
    {
        using var admin = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff);
        using var student = await fixture.CreateSessionAsync(AccountType.Student);
        var request = SampleTask();
        var taskId = await SubmitAsync(faculty, request);
        using var changes = await DecideAsync(admin, taskId, "request_changes", "Clarify the sample work.", 1);
        Assert.Equal(HttpStatusCode.OK, changes.StatusCode);

        using var resubmitted = await faculty.Api.PutAsJsonAsync($"api/v1/tasks/{taskId}",
            request with { Description = "Organize the synthetic files by workshop date." });
        Assert.Equal(HttpStatusCode.OK, resubmitted.StatusCode);
        Assert.DoesNotContain(await BrowseAsync(student, request.Title), row => row.Id == taskId);

        using var stale = await DecideAsync(admin, taskId, "approve", null, 1);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var pending = await ReadAsync<TaskDetailResponse>(admin, $"api/v1/admin/tasks/{taskId}");
        Assert.Equal(2, pending.SubmissionRevision);
        Assert.Equal("pending_review", pending.Task.Status);
        Assert.Equal("request_changes", Assert.Single(pending.ReviewHistory).Decision);

        using var approved = await DecideAsync(admin, taskId, "approve", null, 2);
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var final = await ReadAsync<TaskDetailResponse>(admin, $"api/v1/admin/tasks/{taskId}");
        Assert.Equal(new[] { 2, 1 }, final.ReviewHistory.Select(review => review.SubmissionRevision));
        Assert.Equal("approved", final.Task.Status);
    }

    [PostgresFact]
    public async Task Concurrent_decisions_produce_only_one_history_entry_and_notification()
    {
        using var first = await AdminAsync();
        using var second = await AdminAsync();
        using var faculty = await fixture.CreateSessionAsync(AccountType.FacultyStaff);
        var taskId = await SubmitAsync(faculty, SampleTask());

        var results = await Task.WhenAll(
            DecideAsync(first, taskId, "approve", null, 1),
            DecideAsync(second, taskId, "reject", "Synthetic rejection reason", 1));
        using var firstResult = results[0];
        using var secondResult = results[1];
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict },
            results.Select(response => response.StatusCode).Order());

        await using var db = fixture.OpenDatabase();
        var history = await db.TaskReviewDecisions.SingleAsync(review => review.TaskId == taskId);
        var task = await db.Tasks.SingleAsync(item => item.Id == taskId);
        Assert.Equal(history.Decision == "approve" ? "approved" : "rejected", task.Status);
        Assert.Equal(history.ReviewerId, task.ReviewedBy);
        Assert.Equal(1, await db.Notifications.CountAsync(alert => alert.TaskId == taskId && alert.Event == ReviewAlert));
    }

    private async Task AssertNoModerationAsync(Guid taskId)
    {
        await using var db = fixture.OpenDatabase();
        var task = await db.Tasks.SingleAsync(task => task.Id == taskId);
        Assert.Equal("pending_review", task.Status);
        Assert.Null(task.ReviewedAt);
        Assert.Null(task.ReviewedBy);
        Assert.Null(task.ReviewNote);
        Assert.False(await db.TaskReviewDecisions.AnyAsync(review => review.TaskId == taskId));
        Assert.False(await db.Notifications.AnyAsync(alert => alert.TaskId == taskId && alert.Event == ReviewAlert));
    }

    private Task<TestSession> AdminAsync() => fixture.CreateSessionAsync(AccountType.FacultyStaff, isAdmin: true);

    private static async Task VerifyAsync(TestSession admin, TestSession faculty)
    {
        using var response = await admin.Api.PostAsJsonAsync($"api/v1/admin/users/{faculty.UserId}/verification",
            new VerificationDecisionRequest("approve"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<Guid> SubmitAsync(TestSession faculty, TaskWriteRequest request)
    {
        using var response = await faculty.Api.PostAsJsonAsync("api/v1/tasks", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<QueueItem>())!.Id;
    }

    private static Task<HttpResponseMessage> DecideAsync(
        TestSession admin, Guid taskId, string decision, string? note, int revision) =>
        admin.Api.PostAsJsonAsync($"api/v1/admin/tasks/{taskId}/decision", new TaskReviewRequest(decision, note, revision));

    private static Task<TaskSummaryResponse[]> BrowseAsync(TestSession student, string title) =>
        ReadAsync<TaskSummaryResponse[]>(student, $"api/v1/browse/tasks?search={Uri.EscapeDataString(title)}");

    private static async Task<T> ReadAsync<T>(TestSession session, string route)
    {
        using var response = await session.Api.GetAsync(route);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static TaskWriteRequest SampleTask() => new(
        $"Synthetic moderation task {Guid.NewGuid():N}", "writing_and_editing", "one_time_gig", "Organize synthetic workshop files.",
        null, null, null, null, "medium", 500, false, "upon_completion", null, "remote", null, null,
        null, [], null, null, null, true, false, null);

    public sealed record QueueItem(Guid Id);
}
