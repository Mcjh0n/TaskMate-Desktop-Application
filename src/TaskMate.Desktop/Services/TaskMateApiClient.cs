using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Platform.Storage;
using TaskMate.Contracts;

namespace TaskMate.Desktop.Services;

public sealed class TaskMateApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly HttpClient _httpClient;

    public TaskMateApiClient()
    {
        var baseAddress = Environment.GetEnvironmentVariable("TASKMATE_API_URL")
            ?? "http://localhost:5180/";

        _httpClient = new HttpClient
        {
            BaseAddress = new Uri(baseAddress, UriKind.Absolute),
            Timeout = TimeSpan.FromSeconds(20),
        };
    }

    public async Task<ApiHealthResponse?> GetHealthAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync("api/v1/health", cancellationToken);
        return await response.Content.ReadFromJsonAsync<ApiHealthResponse>(JsonOptions, cancellationToken);
    }

    public void SetAccessToken(string? token) =>
        _httpClient.DefaultRequestHeaders.Authorization = string.IsNullOrWhiteSpace(token)
            ? null
            : new AuthenticationHeaderValue("Bearer", token);

    public Task<SendCodeResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<SendCodeResponse>(HttpMethod.Post, "api/v1/auth/register", request, cancellationToken);

    public Task<SendCodeResponse> VerifyEmailAsync(VerifyEmailRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<SendCodeResponse>(HttpMethod.Post, "api/v1/auth/verify-email", request, cancellationToken);

    public Task<AuthTokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<AuthTokenResponse>(HttpMethod.Post, "api/v1/auth/login", request, cancellationToken);

    public Task LogoutAsync(CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/v1/auth/logout", null, cancellationToken);

    public Task<CurrentUserResponse> GetMeAsync(CancellationToken cancellationToken = default) =>
        GetAsync<CurrentUserResponse>("api/v1/me", cancellationToken);

    public Task<TaskMateConfigurationResponse> GetConfigurationAsync(CancellationToken cancellationToken = default) =>
        GetAsync<TaskMateConfigurationResponse>("api/v1/configuration", cancellationToken);

    public Task<PrivateAccountDetailsResponse> GetPrivateDetailsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<PrivateAccountDetailsResponse>("api/v1/me/private-details", cancellationToken);

    public Task<PrivateAccountDetailsResponse> UpdatePrivateDetailsAsync(PrivateAccountDetailsRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<PrivateAccountDetailsResponse>(HttpMethod.Put, "api/v1/me/private-details", request, cancellationToken);

    public Task<PrivateAccountDetailsResponse> GetAdminUserDetailsAsync(Guid userId, CancellationToken cancellationToken = default) =>
        GetAsync<PrivateAccountDetailsResponse>($"api/v1/admin/users/{userId}", cancellationToken);

    public Task<SendCodeResponse> SendInstitutionalCodeAsync(InstitutionalEmailRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<SendCodeResponse>(HttpMethod.Post, "api/v1/auth/student/institutional-code", request, cancellationToken);

    public Task<CurrentUserResponse> VerifyInstitutionalEmailAsync(VerifyEmailRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<CurrentUserResponse>(HttpMethod.Post, "api/v1/auth/student/institutional-verify", request, cancellationToken);

    public Task<TaskSummaryResponse[]> BrowseAsync(string? search, CancellationToken cancellationToken = default) =>
        GetAsync<TaskSummaryResponse[]>("api/v1/browse/tasks" + Query("search", search), cancellationToken);

    public Task<TaskDetailResponse> GetTaskAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<TaskDetailResponse>($"api/v1/browse/tasks/{id}", cancellationToken);

    public Task<TaskSummaryResponse[]> GetMyTasksAsync(CancellationToken cancellationToken = default) =>
        GetAsync<TaskSummaryResponse[]>("api/v1/tasks/mine", cancellationToken);

    public Task<TaskDetailResponse> GetMyTaskAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<TaskDetailResponse>($"api/v1/tasks/mine/{id}", cancellationToken);

    public Task<JsonElement> CreateTaskAsync(TaskWriteRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, "api/v1/tasks", request, cancellationToken);

    public Task<JsonElement> UpdateTaskAsync(Guid id, TaskWriteRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Put, $"api/v1/tasks/{id}", request, cancellationToken);

    public Task<TaskApplicationResponse> ApplyAsync(Guid taskId, ApplyToTaskRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<TaskApplicationResponse>(HttpMethod.Post, $"api/v1/browse/tasks/{taskId}/applications", request, cancellationToken);

    public Task<TaskApplicationResponse[]> GetMyApplicationsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<TaskApplicationResponse[]>("api/v1/applications/mine", cancellationToken);

    public Task<JsonElement> WithdrawApplicationAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/applications/{applicationId}/withdraw", new { }, cancellationToken);

    public Task<ClassScheduleResponse[]> GetMyScheduleAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ClassScheduleResponse[]>("api/v1/me/class-schedule", cancellationToken);

    public Task<ClassScheduleResponse[]> SaveMyScheduleAsync(SaveClassScheduleRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ClassScheduleResponse[]>(HttpMethod.Put, "api/v1/me/class-schedule", request, cancellationToken);

    public Task<AgreementResponse[]> GetMyAgreementsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AgreementResponse[]>("api/v1/agreements/mine", cancellationToken);

    public Task<AgreementResponse> GetAgreementAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<AgreementResponse>($"api/v1/agreements/{id}", cancellationToken);

    public Task<AgreementResponse> ProposeAgreementVersionAsync(Guid id, AgreementVersionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<AgreementResponse>(HttpMethod.Post, $"api/v1/agreements/{id}/versions", request, cancellationToken);

    public Task<AgreementResponse> ConfirmAgreementVersionAsync(Guid id, Guid versionId, CancellationToken cancellationToken = default) =>
        SendJsonAsync<AgreementResponse>(HttpMethod.Post, $"api/v1/agreements/{id}/versions/{versionId}/confirm", new { }, cancellationToken);

    public Task<JsonElement> CancelAgreementAsync(Guid id, AgreementCancelRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/cancel", request, cancellationToken);

    public Task<JsonElement> MarkDeliveredAsync(Guid id, MarkDeliveredRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/completion/delivered", request, cancellationToken);

    public Task<JsonElement> RecordCompletionAsync(Guid id, RecordCompletionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/completion/complete", request, cancellationToken);

    public Task<JsonElement> MarkPaidAsync(Guid id, MarkPaidRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/payments/mark-paid", request, cancellationToken);

    public Task<JsonElement> ConfirmPaymentAsync(Guid id, ConfirmReceivedRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/payments/confirm-received", request, cancellationToken);

    public Task<JsonElement> ReportPaymentNotReceivedAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/payments/not-received", new { }, cancellationToken);

    public Task<AdminTaskQueueItem[]> GetAdminTasksAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AdminTaskQueueItem[]>("api/v1/admin/tasks", cancellationToken);

    public Task<AdminTaskQueueItem[]> GetReviewedAdminTasksAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AdminTaskQueueItem[]>("api/v1/admin/tasks?reviewed=true", cancellationToken);

    public Task<TaskDetailResponse> GetAdminTaskAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<TaskDetailResponse>($"api/v1/admin/tasks/{id}", cancellationToken);

    public Task<AdminUserQueueItem[]> GetAdminUsersAsync(CancellationToken cancellationToken = default) =>
        GetAsync<AdminUserQueueItem[]>("api/v1/admin/users", cancellationToken);

    public Task<JsonElement> ReviewTaskAsync(Guid id, TaskReviewRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/admin/tasks/{id}/decision", request, cancellationToken);

    public Task<JsonElement> DecideUserVerificationAsync(Guid id, VerificationDecisionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/admin/users/{id}/verification", request, cancellationToken);

    public Task<TaskApplicationResponse[]> GetApplicationsForTaskAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<TaskApplicationResponse[]>($"api/v1/tasks/{id}/applications", cancellationToken);

    public Task<JsonElement> RespondToApplicationAsync(Guid taskId, Guid applicationId, bool accept, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post,
            $"api/v1/tasks/{taskId}/applications/{applicationId}/{(accept ? "accept" : "decline")}", new { }, cancellationToken);

    public Task<ConversationSummaryResponse[]> GetConversationsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ConversationSummaryResponse[]>("api/v1/messages", cancellationToken);

    public Task<ConversationResponse> GetConversationAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<ConversationResponse>($"api/v1/messages/{id}", cancellationToken);

    public Task<ConversationMessageResponse[]> GetMessageUpdatesAsync(Guid id, DateTimeOffset? after, CancellationToken cancellationToken = default) =>
        GetAsync<ConversationMessageResponse[]>($"api/v1/messages/{id}/updates" +
            (after is null ? string.Empty : $"?after={Uri.EscapeDataString(after.Value.ToString("O", CultureInfo.InvariantCulture))}"), cancellationToken);

    public Task<ConversationMessageResponse> SendMessageAsync(Guid id, ConversationMessageRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<ConversationMessageResponse>(HttpMethod.Post, $"api/v1/messages/{id}/send", request, cancellationToken);

    public Task<JsonElement> SetConversationClosedAsync(Guid id, bool closed, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/messages/{id}/{(closed ? "close" : "reopen")}", new { }, cancellationToken);

    public Task<NotificationSummaryResponse> GetNotificationSummaryAsync(CancellationToken cancellationToken = default) =>
        GetAsync<NotificationSummaryResponse>("api/v1/notifications/summary", cancellationToken);

    public Task<JsonElement> MarkNotificationReadAsync(Guid id, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/notifications/{id}/read", new { }, cancellationToken);

    public Task<JsonElement> MarkAllNotificationsReadAsync(CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, "api/v1/notifications/read-all", new { }, cancellationToken);

    public Task<PendingRatingResponse[]> GetPendingRatingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<PendingRatingResponse[]>("api/v1/ratings/pending", cancellationToken);

    public Task<RatingResponse[]> GetRatingsForAgreementAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<RatingResponse[]>($"api/v1/agreements/{id}/ratings", cancellationToken);

    public Task<JsonElement> SubmitRatingAsync(Guid id, SubmitRatingRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{id}/ratings", request, cancellationToken);

    public Task<RatingResponse[]> GetAdminRatingsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<RatingResponse[]>("api/v1/admin/ratings", cancellationToken);

    public Task<JsonElement> ModerateRatingAsync(Guid id, RatingModerationRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/admin/ratings/{id}/moderation", request, cancellationToken);

    public Task<ReportSummaryResponse[]> GetMyReportsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ReportSummaryResponse[]>("api/v1/reports/mine", cancellationToken);

    public Task<ReportDetailsResponse> GetReportAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<ReportDetailsResponse>($"api/v1/reports/{id}", cancellationToken);

    public Task<JsonElement> CreateTaskReportAsync(Guid taskId, CreateReportRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/tasks/{taskId}/reports", request, cancellationToken);

    public Task<JsonElement> CreateApplicantReportAsync(Guid taskId, Guid applicationId, CreateReportRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/tasks/{taskId}/applications/{applicationId}/reports", request, cancellationToken);

    public Task<JsonElement> CreateAgreementReportAsync(Guid agreementId, CreateReportRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/agreements/{agreementId}/reports", request, cancellationToken);

    public Task<JsonElement> AddReportStatementAsync(Guid reportId, ReportStatementRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/reports/{reportId}/statements", request, cancellationToken);

    public Task<JsonElement> ReportMessageAsync(Guid conversationId, Guid messageId, CreateReportRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/messages/{conversationId}/messages/{messageId}/report", request, cancellationToken);

    public Task<JsonElement> UploadReportEvidenceAsync(Guid reportId, IReadOnlyList<IStorageFile> files, CancellationToken cancellationToken = default) =>
        UploadReportEvidenceCoreAsync(reportId, files, cancellationToken);

    private async Task<JsonElement> UploadReportEvidenceCoreAsync(Guid reportId, IReadOnlyList<IStorageFile> files, CancellationToken cancellationToken)
    {
        using var multipart = new MultipartFormDataContent();
        var streams = new List<Stream>();
        try
        {
            foreach (var file in files)
            {
                var stream = await file.OpenReadAsync();
                streams.Add(stream);
                multipart.Add(new StreamContent(stream), "evidence", Path.GetFileName(file.Name));
            }
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/v1/reports/{reportId}/evidence") { Content = multipart };
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            return await ReadAsync<JsonElement>(response, cancellationToken);
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    public async Task DownloadReportEvidenceAsync(Guid reportId, Guid evidenceId, IStorageFile destination, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync($"api/v1/reports/{reportId}/evidence/{evidenceId}", cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw await TaskMateApiException.FromResponseAsync(response, cancellationToken);
        await using var output = await destination.OpenWriteAsync();
        await response.Content.CopyToAsync(output, cancellationToken);
    }

    public Task<ReportSummaryResponse[]> GetAdminReportsAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ReportSummaryResponse[]>("api/v1/admin/reports", cancellationToken);

    public Task<JsonElement> DecideReportAsync(Guid reportId, ReportDecisionRequest request, CancellationToken cancellationToken = default) =>
        SendJsonAsync<JsonElement>(HttpMethod.Post, $"api/v1/admin/reports/{reportId}/decision", request, cancellationToken);

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(path, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string path, object payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = JsonContent.Create(payload, options: JsonOptions),
        };
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    private async Task SendAsync(HttpMethod method, string path, object? payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (payload is not null)
            request.Content = JsonContent.Create(payload, options: JsonOptions);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw await TaskMateApiException.FromResponseAsync(response, cancellationToken);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (!response.IsSuccessStatusCode)
            throw await TaskMateApiException.FromResponseAsync(response, cancellationToken);
        var result = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        return result ?? throw new TaskMateApiException("The API returned an empty response.");
    }

    private static string Query(string key, string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : $"?{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value.Trim())}";
}

public sealed record AdminTaskQueueItem(Guid Id, string Title, string Category, DateTimeOffset CreatedAt, string PosterName, string? Status = null);
public sealed record AdminUserQueueItem(Guid Id, string Name, string AccountType, string VerificationStatus, DateTimeOffset SubmittedAt);

public sealed class TaskMateApiException(string message, System.Net.HttpStatusCode? statusCode = null) : Exception(message)
{
    public System.Net.HttpStatusCode? StatusCode { get; } = statusCode;
    internal static async Task<TaskMateApiException> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = $"TaskMate API returned {(int)response.StatusCode} {response.ReasonPhrase}.";
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    var validationMessage = root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object
                        ? errors.EnumerateObject()
                            .Where(field => field.Value.ValueKind == JsonValueKind.Array)
                            .SelectMany(field => field.Value.EnumerateArray())
                            .Where(value => value.ValueKind == JsonValueKind.String)
                            .Select(value => value.GetString())
                            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                        : null;
                    message = validationMessage ?? ReadText(root, "message") ?? ReadText(root, "title") ?? message;
                }
            }
            catch (JsonException)
            {
                // Do not display an unstructured response body that may contain private server data.
            }
        }
        return new TaskMateApiException(message, response.StatusCode);
    }

    private static string? ReadText(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;
}
