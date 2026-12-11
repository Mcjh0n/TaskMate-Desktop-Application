using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskMate.Contracts;
using TaskMate.Desktop.Services;
using TaskMate.Domain.Access;

namespace TaskMate.Desktop.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private enum ScheduleOption { Fixed, Flexible, ToBeDiscussed }

    private readonly TaskMateApiClient _api = new();
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _messagePolling;
    private CancellationTokenSource? _notificationPolling;
    private int _pollSeconds = 15;
    private int _busyCount;
    private string[] _reportEvidenceExtensions = ["jpg", "jpeg", "png", "pdf"];
    private int _reportEvidenceMaxFiles = 5;
    private long _reportEvidenceMaxBytes = 5_242_880;

    public ObservableCollection<TaskMateOption> AccountOptions { get; } = [];
    public ObservableCollection<TaskMateOption> Categories { get; } = [];
    public ObservableCollection<TaskMateOption> WorkTypes { get; } = [];
    public ObservableCollection<TaskMateOption> WorkModes { get; } = [];
    public ObservableCollection<TaskMateOption> PayTimings { get; } = [];
    public ObservableCollection<TaskMateOption> DaysOfWeek { get; } = [];
    public ObservableCollection<TaskDayChoice> TaskDays { get; } = [];
    public ObservableCollection<TaskMateOption> PaymentMethods { get; } = [];
    public ObservableCollection<TaskMateOption> ReportTypes { get; } = [];
    public ObservableCollection<TaskMateOption> ReportDecisions { get; } = [];
    public ObservableCollection<TaskMateOption> ReportOutcomes { get; } = [];
    public ObservableCollection<ConversationSummaryResponse> Conversations { get; } = [];
    public ObservableCollection<ConversationMessageResponse> ConversationMessages { get; } = [];
    public ObservableCollection<NotificationResponse> NotificationItems { get; } = [];
    public ObservableCollection<PendingRatingResponse> PendingRatings { get; } = [];
    public IReadOnlyList<RatingStar> RatingStars { get; } = Enumerable.Range(1, 5).Select(value => new RatingStar(value)).ToArray();
    public ObservableCollection<RatingResponse> AgreementRatings { get; } = [];
    public ObservableCollection<RatingResponse> AdminRatings { get; } = [];
    public ObservableCollection<ReportSummaryResponse> MyReports { get; } = [];
    public ObservableCollection<ReportSummaryResponse> AdminReports { get; } = [];
    public ObservableCollection<TaskSummaryResponse> BrowseTasks { get; } = [];
    public ObservableCollection<TaskSummaryResponse> MyTasks { get; } = [];
    public ObservableCollection<TaskApplicationResponse> MyApplications { get; } = [];
    public ObservableCollection<TaskApplicationResponse> TaskApplications { get; } = [];
    public ObservableCollection<AgreementResponse> MyAgreements { get; } = [];
    public ObservableCollection<ClassScheduleResponse> ClassSchedule { get; } = [];
    public ObservableCollection<AdminTaskQueueItem> AdminTasks { get; } = [];
    public ObservableCollection<AdminUserQueueItem> AdminUsers { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowConnectionStatus))]
    private string apiStatus = "Checking API…";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowConnectionStatus))]
    private string databaseStatus = "Waiting for API";
    [ObservableProperty] private string statusMessage = string.Empty;
    [ObservableProperty] private string errorMessage = string.Empty;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private TaskMateOption? selectedAccountOption;
    [ObservableProperty] private TaskMateOption? selectedCategoryOption;
    [ObservableProperty] private TaskMateOption? selectedWorkTypeOption;
    [ObservableProperty] private TaskMateOption? selectedWorkModeOption;
    [ObservableProperty] private TaskMateOption? selectedPayTimingOption;
    [ObservableProperty] private TaskMateOption? selectedScheduleDayOption;
    [ObservableProperty] private TaskMateOption? selectedPaymentMethodOption;
    [ObservableProperty] private TaskMateOption? selectedReportTypeOption;
    [ObservableProperty] private TaskMateOption? selectedReportDecisionOption;
    [ObservableProperty] private TaskMateOption? selectedReportOutcomeOption;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSignedIn)), NotifyPropertyChangedFor(nameof(IsSignedOut)), NotifyPropertyChangedFor(nameof(IsAdmin)), NotifyPropertyChangedFor(nameof(CanBrowse)), NotifyPropertyChangedFor(nameof(CanApply)), NotifyPropertyChangedFor(nameof(CanPost))]
    private CurrentUserResponse? currentUser;
    [ObservableProperty] private string accessToken = string.Empty;
    [ObservableProperty] private string activePage = "Browse";
    [ObservableProperty] private string pageTitle = "Browse tasks";
    [ObservableProperty] private Guid? editingTaskId;
    [ObservableProperty] private string authMode = "SignIn";
    [ObservableProperty] private string loginEmail = string.Empty;
    [ObservableProperty] private string loginPassword = string.Empty;
    [ObservableProperty] private string registrationName = string.Empty;
    [ObservableProperty] private string registrationEmail = string.Empty;
    [ObservableProperty] private string registrationPassword = string.Empty;
    [ObservableProperty] private string registrationPasswordConfirmation = string.Empty;
    [ObservableProperty] private string registrationType = "student";
    [ObservableProperty] private string registrationIdNumber = string.Empty;
    [ObservableProperty] private string registrationAffiliation = string.Empty;
    [ObservableProperty] private string registrationOrganization = string.Empty;
    [ObservableProperty] private string registrationPosition = string.Empty;
    [ObservableProperty] private string registrationSupportingInfo = string.Empty;
    [ObservableProperty] private string verificationEmail = string.Empty;
    [ObservableProperty] private string verificationCode = string.Empty;
    [ObservableProperty] private string institutionalEmail = string.Empty;
    [ObservableProperty] private string messageDraft = string.Empty;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SubmitRatingCommand))]
    private PendingRatingResponse? selectedPendingRating;
    [ObservableProperty] private RatingResponse? selectedAdminRating;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(RatingSelectionLabel)), NotifyCanExecuteChangedFor(nameof(SubmitRatingCommand))]
    private int ratingOverall;
    [ObservableProperty] private string ratingModerationReason = string.Empty;
    [ObservableProperty] private string reportDescription = string.Empty;
    [ObservableProperty] private string reportStatementDraft = string.Empty;
    [ObservableProperty] private string reportAdminNote = string.Empty;
    [ObservableProperty] private string reportResolutionMessage = string.Empty;
    [ObservableProperty] private string reportContext = string.Empty;
    [ObservableProperty] private ReportSummaryResponse? selectedReport;
    [ObservableProperty] private ReportSummaryResponse? selectedAdminReport;
    [ObservableProperty] private ReportDetailsResponse? reportDetails;
    [ObservableProperty] private ReportDetailsResponse? adminReportDetails;
    [ObservableProperty] private Guid? reportTaskId;
    [ObservableProperty] private Guid? reportAgreementId;
    [ObservableProperty] private Guid? reportConversationId;
    [ObservableProperty] private Guid? reportMessageId;
    [ObservableProperty] private Guid? reportApplicationTaskId;
    [ObservableProperty] private Guid? reportApplicationId;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnreadNotifications))] private int unreadNotificationCount;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnreadConversations))] private int unreadConversationCount;
    [ObservableProperty] private bool isDarkMode;
    [ObservableProperty] private string privateIdNumber = string.Empty;
    [ObservableProperty] private string privateAffiliation = string.Empty;
    [ObservableProperty] private string privateOrganizationName = string.Empty;
    [ObservableProperty] private string privatePosition = string.Empty;
    [ObservableProperty] private string privateSupportingInfo = string.Empty;
    [ObservableProperty] private PrivateAccountDetailsResponse? privateDetails;
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private TaskSummaryResponse? selectedTask;
    [ObservableProperty] private TaskDetailResponse? selectedTaskDetail;
    [ObservableProperty] private string applicationMessage = string.Empty;
    [ObservableProperty] private string proposedAmountText = string.Empty;
    [ObservableProperty] private bool checkedVerificationBadge;
    [ObservableProperty] private bool checkedRatingSummary;
    [ObservableProperty] private TaskSummaryResponse? selectedOwnTask;
    [ObservableProperty] private TaskDetailResponse? selectedOwnTaskDetail;
    [ObservableProperty] private ConversationSummaryResponse? selectedConversation;
    [ObservableProperty] private ConversationMessageResponse? selectedConversationMessage;
    [ObservableProperty] private TaskApplicationResponse? selectedApplication;
    [ObservableProperty] private AgreementResponse? selectedAgreement;
    [ObservableProperty] private string taskTitle = string.Empty;
    [ObservableProperty] private string taskDescription = string.Empty;
    [ObservableProperty] private string taskCategory = string.Empty;
    [ObservableProperty] private string taskWorkType = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NeedsWorkplace))]
    private string taskWorkMode = string.Empty;
    [ObservableProperty] private string taskComplexity = "medium";
    [ObservableProperty] private string taskBudgetText = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasFixedBudget))]
    private bool taskBudgetDiscussed;
    [ObservableProperty] private string taskPayTiming = string.Empty;
    [ObservableProperty] private string taskPayTimingNote = string.Empty;
    [ObservableProperty] private string taskDurationText = string.Empty;
    [ObservableProperty] private string taskRequiredActivities = string.Empty;
    [ObservableProperty] private string taskDeliverables = string.Empty;
    [ObservableProperty] private string taskSkills = string.Empty;
    [ObservableProperty] private string taskDeadlineText = string.Empty;
    [ObservableProperty] private string taskScheduleStart = "09:00";
    [ObservableProperty] private string taskScheduleEnd = "17:00";
    [ObservableProperty] private string taskScheduleNote = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasFixedSchedule))]
    private int taskScheduleOption = -1;
    [ObservableProperty] private bool? taskCanHoursChange;
    [ObservableProperty] private bool hasExistingWorkDetails;
    [ObservableProperty] private string taskWorkplaceName = string.Empty;
    [ObservableProperty] private string taskWorkplaceAddress = string.Empty;
    [ObservableProperty] private string scheduleDay = string.Empty;
    [ObservableProperty] private string scheduleStart = "08:00";
    [ObservableProperty] private string scheduleEnd = "09:00";
    [ObservableProperty] private string scheduleLabel = string.Empty;
    [ObservableProperty] private ClassScheduleResponse? selectedClassBlock;
    [ObservableProperty] private string reviewNote = string.Empty;
    [ObservableProperty] private AdminTaskQueueItem? selectedAdminTask;
    [ObservableProperty] private TaskDetailResponse? selectedAdminTaskDetail;
    [ObservableProperty] private AdminUserQueueItem? selectedAdminUser;
    [ObservableProperty] private PrivateAccountDetailsResponse? selectedAdminUserDetails;
    [ObservableProperty] private string agreementCancellationReason = string.Empty;
    [ObservableProperty] private string versionDeliverables = string.Empty;
    [ObservableProperty] private string versionTerms = string.Empty;
    [ObservableProperty] private string versionFinalAmount = string.Empty;
    [ObservableProperty] private string versionDueDate = string.Empty;
    [ObservableProperty] private string versionPaymentArrangement = string.Empty;
    [ObservableProperty] private string paymentAmount = string.Empty;
    [ObservableProperty] private string paymentDate = string.Empty;
    [ObservableProperty] private string paymentMethod = string.Empty;
    [ObservableProperty] private string paymentNote = string.Empty;
    [ObservableProperty] private bool confirmPaymentReceived;

    public bool IsSignedIn => CurrentUser is not null;
    public bool ShowConnectionStatus => ApiStatus != "Connected" || DatabaseStatus != "Connected";
    public bool NeedsWorkplace => TaskWorkMode is "onsite" or "hybrid";
    public bool HasFixedBudget => !TaskBudgetDiscussed;
    public bool HasFixedSchedule => TaskScheduleOption == (int)ScheduleOption.Fixed;
    public string RatingSelectionLabel => RatingOverall is >= 1 and <= 5
        ? $"{RatingStars[RatingOverall - 1].Label} selected" : "Choose a rating";
    public bool IsSignedOut => CurrentUser is null;
    public bool IsAdmin => CurrentUser?.IsAdministrator == true;
    public ThemeVariant CurrentThemeVariant => IsDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
    public string ThemeToggleLabel => IsDarkMode ? "Switch to light theme" : "Switch to dark theme";
    public string ThemeIconGlyph => IsDarkMode ? "\uE706" : "\uE708";
    public string CurrentUserInitials
    {
        get
        {
            var words = (CurrentUser?.Name ?? "?").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words.Length > 1
                ? string.Concat(char.ToUpperInvariant(words[0][0]), char.ToUpperInvariant(words[^1][0]))
                : words.Length == 1 ? words[0][..1].ToUpperInvariant() : "?";
        }
    }
    public bool HasUnreadNotifications => UnreadNotificationCount > 0;
    public bool HasUnreadConversations => UnreadConversationCount > 0;
    public bool CanBrowse => CurrentUser?.CanBrowse == true;
    public bool CanApply => CurrentUser?.CanApply == true;
    public bool CanPost => CurrentUser?.CanPost == true;
    public bool CanMessage => CurrentUser?.IsAdministrator != true
        && string.Equals(CurrentUser?.VerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase);
    public bool CanRate => CanMessage;
    public bool CanReviewRatings => CanRate || IsAdmin;
    public bool CanReport => CanMessage;
    public bool CanEditSelectedTask => CanPost && SelectedOwnTask?.Status is "approved" or "rejected" or "changes_requested";
    public string TaskSubmitButtonText => EditingTaskId is null ? "Submit for administrator review" : "Resubmit changes for review";
    public bool IsSignInMode => AuthMode == "SignIn";
    public bool IsRegisterMode => AuthMode == "Register";
    public bool IsVerifyMode => AuthMode == "Verify";
    public bool IsBrowsePage => ActivePage == "Browse";
    public bool IsMyTasksPage => ActivePage == "MyTasks";
    public bool IsApplicationsPage => ActivePage == "Applications";
    public bool IsAgreementsPage => ActivePage == "Agreements";
    public bool IsSchedulePage => ActivePage == "Schedule";
    public bool IsPostTaskPage => ActivePage == "PostTask";
    public bool IsAdminPage => ActivePage == "Admin";
    public bool IsVerificationPage => ActivePage == "Verification";
    public bool IsMessagesPage => ActivePage == "Messages";
    public bool IsNotificationsPage => ActivePage == "Notifications";
    public bool IsRatingsPage => ActivePage == "Ratings";
    public bool IsReportsPage => ActivePage == "Reports";
    public bool IsAdminReportsPage => ActivePage == "AdminReports";
    public bool HasScheduleConflicts { get; private set; }
    public string ScheduleFitMessage { get; private set; } = "Save your classes to compare fixed work hours.";
    public bool IsOrganizationRegistration => string.Equals(RegistrationType, "Organization", StringComparison.OrdinalIgnoreCase);
    public bool IsStudentRegistration => string.Equals(RegistrationType, "Student", StringComparison.OrdinalIgnoreCase);
    public bool IsFacultyRegistration => string.Equals(RegistrationType, "FacultyStaff", StringComparison.OrdinalIgnoreCase);
    public bool IsStudentAccount => string.Equals(CurrentUser?.AccountType, "Student", StringComparison.OrdinalIgnoreCase);
    public bool IsFacultyAccount => string.Equals(CurrentUser?.AccountType, "FacultyStaff", StringComparison.OrdinalIgnoreCase);
    public bool IsOrganizationAccount => string.Equals(CurrentUser?.AccountType, "Organization", StringComparison.OrdinalIgnoreCase);

    public MainViewModel() => _ = InitializeAsync();

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        OnPropertyChanged(nameof(CurrentThemeVariant));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeIconGlyph));
    }

    private async Task InitializeAsync()
    {
        try
        {
            var configuration = await _api.GetConfigurationAsync(_lifetime.Token);
            Replace(AccountOptions, configuration.UserTypes);
            Replace(Categories, configuration.Categories);
            Replace(WorkTypes, configuration.WorkTypes);
            Replace(WorkModes, configuration.WorkModes);
            Replace(PayTimings, configuration.PayTimings);
            Replace(DaysOfWeek, configuration.DaysOfWeek);
            Replace(TaskDays, configuration.DaysOfWeek.Select(option => new TaskDayChoice(option)));
            Replace(PaymentMethods, configuration.PaymentMethods);
            Replace(ReportTypes, configuration.ReportTypes);
            Replace(ReportDecisions, configuration.ReportDecisions);
            Replace(ReportOutcomes, configuration.ReportOutcomes);
            _reportEvidenceExtensions = configuration.ReportEvidenceExtensions;
            _reportEvidenceMaxFiles = configuration.ReportEvidenceMaxFiles;
            _reportEvidenceMaxBytes = configuration.ReportEvidenceMaxBytes;
            _pollSeconds = Math.Clamp(configuration.NotificationsPollSeconds, 5, 120);
            SelectedAccountOption = AccountOptions.FirstOrDefault();
            SelectedScheduleDayOption = DaysOfWeek.FirstOrDefault();
            SelectedPaymentMethodOption = PaymentMethods.FirstOrDefault();
            SelectedReportTypeOption = ReportTypes.FirstOrDefault();
            SelectedReportDecisionOption = ReportDecisions.FirstOrDefault();
            SelectedReportOutcomeOption = ReportOutcomes.FirstOrDefault();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskMateApiException or TaskCanceledException)
        {
            ErrorMessage = "TaskMate configuration could not be loaded. Check the API connection.";
        }

        await CheckConnectionAsync();
    }

    [RelayCommand]
    private async Task CheckConnectionAsync()
    {
        try
        {
            var health = await _api.GetHealthAsync(_lifetime.Token);
            ApiStatus = health?.Status == "ok" ? "Connected" : "API is available";
            DatabaseStatus = health?.Database == "connected" ? "Connected" : "Unavailable";
        }
        catch (HttpRequestException)
        {
            ApiStatus = "API is not reachable";
            DatabaseStatus = "Start PostgreSQL and the TaskMate API";
        }
        catch (TaskCanceledException)
        {
            ApiStatus = "API check timed out";
            DatabaseStatus = "Check the API address and database";
        }
    }

    [RelayCommand]
    private void ShowSignIn() { AuthMode = "SignIn"; ClearMessages(); }

    [RelayCommand]
    private void ShowRegistration() { AuthMode = "Register"; ClearMessages(); }

    [RelayCommand]
    private void ShowVerification()
    {
        VerificationEmail = string.IsNullOrWhiteSpace(RegistrationEmail) ? LoginEmail.Trim() : RegistrationEmail.Trim();
        VerificationCode = string.Empty;
        AuthMode = "Verify";
        ClearMessages();
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        await RunAsync(async () =>
        {
            var token = await _api.LoginAsync(new LoginRequest(LoginEmail.Trim(), LoginPassword), _lifetime.Token);
            AccessToken = token.AccessToken;
            _api.SetAccessToken(AccessToken);
            CurrentUser = token.User;
            LoginPassword = string.Empty;
            StatusMessage = $"Welcome, {token.User.Name}.";
            await LoadPageAsync(GetLandingPage());
            if (token.User.AccountType == "Student") await LoadMyScheduleAsync();
        });
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        await RunAsync(async () =>
        {
            if (!Enum.TryParse<AccountType>(RegistrationType, true, out var type))
                throw new InvalidOperationException("Choose an account type.");
            var request = new RegisterRequest(
                RegistrationName.Trim(), RegistrationEmail.Trim(), RegistrationPassword,
                RegistrationPasswordConfirmation, type,
                NullIfEmpty(RegistrationIdNumber), NullIfEmpty(RegistrationAffiliation),
                NullIfEmpty(RegistrationOrganization), NullIfEmpty(RegistrationPosition),
                NullIfEmpty(RegistrationSupportingInfo));
            var result = await _api.RegisterAsync(request, _lifetime.Token);
            VerificationEmail = RegistrationEmail.Trim();
            AuthMode = "Verify";
            StatusMessage = result.Message;
        });
    }

    [RelayCommand]
    private async Task VerifyEmailAsync()
    {
        await RunAsync(async () =>
        {
            var result = await _api.VerifyEmailAsync(new VerifyEmailRequest(VerificationEmail.Trim(), VerificationCode.Trim()), _lifetime.Token);
            AuthMode = "SignIn";
            LoginEmail = VerificationEmail.Trim();
            VerificationCode = string.Empty;
            StatusMessage = result.Message;
        });
    }

    [RelayCommand]
    private async Task SendInstitutionalCodeAsync()
    {
        await RunAsync(async () =>
        {
            var response = await _api.SendInstitutionalCodeAsync(new InstitutionalEmailRequest(InstitutionalEmail.Trim()), _lifetime.Token);
            VerificationEmail = InstitutionalEmail.Trim();
            StatusMessage = response.Message;
        });
    }

    [RelayCommand]
    private async Task VerifyInstitutionalEmailAsync()
    {
        await RunAsync(async () =>
        {
            CurrentUser = await _api.VerifyInstitutionalEmailAsync(
                new VerifyEmailRequest(InstitutionalEmail.Trim(), VerificationCode.Trim()), _lifetime.Token);
            PrivateDetails = await _api.GetPrivateDetailsAsync(_lifetime.Token);
            PopulatePrivateDetails();
            StatusMessage = "Institutional email verified. Your account status has been updated.";
        });
    }

    [RelayCommand]
    private async Task ShowVerificationSettingsAsync() => await LoadPageAsync("Verification");

    [RelayCommand]
    private async Task SavePrivateDetailsAsync()
    {
        await RunAsync(async () =>
        {
            PrivateDetails = await _api.UpdatePrivateDetailsAsync(new PrivateAccountDetailsRequest(
                NullIfEmpty(PrivateIdNumber), NullIfEmpty(PrivateAffiliation),
                NullIfEmpty(PrivateOrganizationName), NullIfEmpty(PrivatePosition),
                NullIfEmpty(PrivateSupportingInfo)), _lifetime.Token);
            CurrentUser = await _api.GetMeAsync(_lifetime.Token);
            StatusMessage = "Private verification details saved. Verification status: " + PrivateDetails.VerificationStatus + ".";
        });
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        try { await _api.LogoutAsync(_lifetime.Token); }
        catch { /* Local sign-out still clears the session if the API is offline. */ }
        _api.SetAccessToken(null);
        StopMessagePolling();
        StopNotificationPolling();
        AccessToken = string.Empty;
        CurrentUser = null;
        LoginEmail = LoginPassword = string.Empty;
        ResetTaskForm();
        BrowseTasks.Clear();
        MyTasks.Clear();
        MyApplications.Clear();
        MyAgreements.Clear();
        ClassSchedule.Clear();
        Conversations.Clear();
        ConversationMessages.Clear();
        NotificationItems.Clear();
        PendingRatings.Clear();
        SelectedPendingRating = null;
        AgreementRatings.Clear();
        AdminRatings.Clear();
        MyReports.Clear();
        AdminReports.Clear();
        ReportDetails = null;
        PrivateDetails = null;
        SelectedConversation = null;
        SelectedConversationMessage = null;
        SelectedReport = null;
        SelectedAdminReport = null;
        ReportDescription = string.Empty;
        ReportStatementDraft = string.Empty;
        ReportContext = string.Empty;
        StatusMessage = "You have signed out.";
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private async Task ShowBrowseAsync() => await LoadPageAsync("Browse");
    [RelayCommand]
    private async Task ShowMyTasksAsync() => await LoadPageAsync("MyTasks");
    [RelayCommand]
    private async Task ShowApplicationsAsync() => await LoadPageAsync("Applications");
    [RelayCommand]
    private async Task ShowAgreementsAsync() => await LoadPageAsync("Agreements");
    [RelayCommand]
    private async Task ShowScheduleAsync() => await LoadPageAsync("Schedule");
    [RelayCommand]
    private async Task ShowPostTaskAsync() => await LoadPageAsync("PostTask");
    [RelayCommand]
    private async Task ShowAdminAsync() => await LoadPageAsync("Admin");

    [RelayCommand]
    private async Task ShowVerificationPageAsync() => await LoadPageAsync("Verification");

    [RelayCommand]
    private async Task ShowMessagesAsync() => await LoadPageAsync("Messages");

    [RelayCommand]
    private async Task ShowNotificationsAsync() => await LoadPageAsync("Notifications");

    [RelayCommand]
    private async Task ShowRatingsAsync() => await LoadPageAsync("Ratings");

    [RelayCommand]
    private async Task ShowReportsAsync() => await LoadPageAsync("Reports");

    [RelayCommand]
    private async Task ShowAdminReportsAsync() => await LoadPageAsync("AdminReports");

    [RelayCommand]
    private async Task StartTaskReportAsync()
    {
        if (SelectedTask is null) return;
        ReportTaskId = SelectedTask.Id;
        ReportAgreementId = null;
        ReportConversationId = null;
        ReportMessageId = null;
        ReportApplicationTaskId = null;
        ReportApplicationId = null;
        ReportContext = $"Task: {SelectedTask.Title}";
        await LoadPageAsync("Reports");
    }

    [RelayCommand]
    private async Task StartAgreementReportAsync()
    {
        if (SelectedAgreement is null) return;
        ReportTaskId = null;
        ReportAgreementId = SelectedAgreement.Id;
        ReportConversationId = null;
        ReportMessageId = null;
        ReportApplicationTaskId = null;
        ReportApplicationId = null;
        ReportContext = $"Agreement: {SelectedAgreement.TaskTitle}";
        await LoadPageAsync("Reports");
    }

    [RelayCommand]
    private async Task StartMessageReportAsync(ConversationMessageResponse? message)
    {
        if (SelectedConversation is null || message is null || message.SenderId == CurrentUser?.Id) return;
        ReportTaskId = null;
        ReportAgreementId = null;
        ReportConversationId = SelectedConversation.Id;
        ReportMessageId = message.Id;
        ReportApplicationTaskId = null;
        ReportApplicationId = null;
        ReportContext = $"Message in: {SelectedConversation.TaskTitle}";
        await LoadPageAsync("Reports");
    }

    [RelayCommand]
    private async Task StartApplicantReportAsync()
    {
        if (SelectedOwnTask is null || SelectedApplication is null) return;
        ReportTaskId = null;
        ReportAgreementId = null;
        ReportConversationId = null;
        ReportMessageId = null;
        ReportApplicationTaskId = SelectedOwnTask.Id;
        ReportApplicationId = SelectedApplication.Id;
        ReportContext = $"Applicant: {SelectedApplication.ApplicantName} — {SelectedOwnTask.Title}";
        await LoadPageAsync("Reports");
    }

    [RelayCommand]
    private async Task CreateReportAsync()
    {
        if (SelectedReportTypeOption is null) return;
        if (ReportTaskId is null && ReportAgreementId is null && (ReportConversationId is null || ReportMessageId is null)
            && (ReportApplicationTaskId is null || ReportApplicationId is null))
        {
            ErrorMessage = "Open a task, agreement, or message first, then choose Report.";
            return;
        }
        await RunAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(ReportDescription))
                throw new InvalidOperationException("Describe the concern before submitting the report.");
            var request = new CreateReportRequest(SelectedReportTypeOption.Key, ReportDescription.Trim());
            var created = ReportApplicationTaskId is Guid applicationTaskId && ReportApplicationId is Guid applicationId
                ? await _api.CreateApplicantReportAsync(applicationTaskId, applicationId, request, _lifetime.Token)
                : ReportTaskId is Guid taskId
                ? await _api.CreateTaskReportAsync(taskId, request, _lifetime.Token)
                : ReportAgreementId is Guid agreementId
                    ? await _api.CreateAgreementReportAsync(agreementId, request, _lifetime.Token)
                    : await _api.ReportMessageAsync(ReportConversationId!.Value, ReportMessageId!.Value, request, _lifetime.Token);
            var reportId = created.GetProperty("id").GetGuid();
            ReportDescription = string.Empty;
            ReportContext = string.Empty;
            ReportTaskId = ReportAgreementId = ReportConversationId = ReportMessageId = null;
            ReportApplicationTaskId = ReportApplicationId = null;
            await LoadMyReportsAsync();
            SelectedReport = MyReports.FirstOrDefault(item => item.Id == reportId);
            StatusMessage = "Your report was sent to the administrator team.";
        });
    }

    [RelayCommand]
    private async Task SubmitReportStatementAsync()
    {
        var report = SelectedReport ?? SelectedAdminReport;
        if (report is null) return;
        await RunAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(ReportStatementDraft))
                throw new InvalidOperationException("Write a short statement before sending it.");
            await _api.AddReportStatementAsync(report.Id, new ReportStatementRequest(ReportStatementDraft.Trim()), _lifetime.Token);
            ReportStatementDraft = string.Empty;
            ReportDetails = await _api.GetReportAsync(report.Id, _lifetime.Token);
            StatusMessage = "Your statement was added to the report.";
        });
    }

    [RelayCommand]
    private async Task DecideSelectedReportAsync()
    {
        var report = SelectedAdminReport;
        if (report is null || SelectedReportDecisionOption is null || SelectedReportOutcomeOption is null) return;
        await RunAsync(async () =>
        {
            await _api.DecideReportAsync(report.Id, new ReportDecisionRequest(
                SelectedReportDecisionOption.Key, SelectedReportOutcomeOption.Key,
                NullIfEmpty(ReportAdminNote), NullIfEmpty(ReportResolutionMessage)), _lifetime.Token);
            ReportAdminNote = string.Empty;
            ReportResolutionMessage = string.Empty;
            await LoadAdminReportsAsync();
            StatusMessage = "The report decision was recorded.";
        });
    }

    [RelayCommand]
    private async Task UploadReportEvidenceAsync()
    {
        var reportId = ReportDetails?.Report.Id;
        var storage = GetStorageProvider();
        if (reportId is null || storage is null) return;
        await RunAsync(async () =>
        {
            var patterns = _reportEvidenceExtensions.Select(extension => $"*.{extension.TrimStart('.').ToLowerInvariant()}").ToArray();
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose report evidence",
                AllowMultiple = true,
                FileTypeFilter = patterns.Length == 0 ? null : [new FilePickerFileType("Supported evidence") { Patterns = patterns }],
            });
            if (files.Count == 0) return;
            await _api.UploadReportEvidenceAsync(reportId.Value, files, _lifetime.Token);
            ReportDetails = await _api.GetReportAsync(reportId.Value, _lifetime.Token);
            StatusMessage = $"Evidence uploaded. This report allows up to {_reportEvidenceMaxFiles} files, with a maximum of {Math.Max(1, _reportEvidenceMaxBytes / 1_048_576)} MB per file.";
        });
    }

    [RelayCommand]
    private async Task DownloadReportEvidenceAsync(ReportEvidenceResponse? evidence)
    {
        var reportId = ReportDetails?.Report.Id;
        var storage = GetStorageProvider();
        if (reportId is null || evidence is null || storage is null) return;
        await RunAsync(async () =>
        {
            var destination = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save report evidence",
                SuggestedFileName = evidence.OriginalName,
            });
            if (destination is null) return;
            await _api.DownloadReportEvidenceAsync(reportId.Value, evidence.Id, destination, _lifetime.Token);
            StatusMessage = "Evidence saved.";
        });
    }

    [RelayCommand]
    private async Task SearchAsync() => await LoadBrowseAsync();

    [RelayCommand]
    private async Task RefreshAsync() => await LoadPageAsync(ActivePage);

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (SelectedTask is null) return;
        await RunAsync(async () =>
        {
            decimal? amount = null;
            if (!string.IsNullOrWhiteSpace(ProposedAmountText))
            {
                if (!decimal.TryParse(ProposedAmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
                    throw new InvalidOperationException("Enter a valid proposed amount.");
                amount = parsed;
            }
            await _api.ApplyAsync(SelectedTask.Id,
                new ApplyToTaskRequest(ApplicationMessage.Trim(), amount, CheckedVerificationBadge, CheckedRatingSummary), _lifetime.Token);
            ApplicationMessage = string.Empty;
            ProposedAmountText = string.Empty;
            StatusMessage = "Your application was sent.";
            await LoadApplicationsAsync();
        });
    }

    [RelayCommand]
    private async Task CreateTaskAsync()
    {
        await RunAsync(async () =>
        {
            var request = BuildTaskWriteRequest();
            var wasEditing = EditingTaskId is not null;
            if (EditingTaskId is Guid taskId)
                await _api.UpdateTaskAsync(taskId, request, _lifetime.Token);
            else
                await _api.CreateTaskAsync(request, _lifetime.Token);
            ResetTaskForm();
            await LoadPageAsync("MyTasks");
            StatusMessage = wasEditing ? "Changes submitted for review." : "Task submitted for review.";
        });
    }

    [RelayCommand]
    private async Task EditSelectedTaskAsync()
    {
        if (SelectedOwnTask is null || !CanEditSelectedTask) return;
        await RunAsync(async () =>
        {
            var details = await _api.GetMyTaskAsync(SelectedOwnTask.Id, _lifetime.Token);
            EditingTaskId = details.Task.Id;
            PopulateTaskForm(details);
            await LoadPageAsync("PostTask");
        });
    }

    [RelayCommand]
    private async Task AddClassBlockAsync()
    {
        await RunAsync(() =>
        {
            var start = ParseRequiredTime(ScheduleStart, "class start time");
            var end = ParseRequiredTime(ScheduleEnd, "class end time");
            if (end <= start) throw new InvalidOperationException("The class end time must be after the start time.");
            ClassSchedule.Add(new ClassScheduleResponse(ScheduleDay, start, end, NullIfEmpty(ScheduleLabel)));
            ScheduleLabel = string.Empty;
            return Task.CompletedTask;
        });
    }

    [RelayCommand]
    private void RemoveClassBlock(ClassScheduleResponse? block)
    {
        if (block is not null) ClassSchedule.Remove(block);
        RefreshScheduleFit();
    }

    [RelayCommand]
    private void RemoveSelectedClassBlock()
    {
        if (SelectedClassBlock is not null) ClassSchedule.Remove(SelectedClassBlock);
        SelectedClassBlock = null;
        RefreshScheduleFit();
    }

    [RelayCommand]
    private async Task SaveClassScheduleAsync()
    {
        await RunAsync(async () =>
        {
            var blocks = ClassSchedule.Select(item => new ClassScheduleBlockRequest(item.Day, item.StartTime, item.EndTime, item.Label)).ToArray();
            var saved = await _api.SaveMyScheduleAsync(new SaveClassScheduleRequest(blocks), _lifetime.Token);
            Replace(ClassSchedule, saved);
            RefreshScheduleFit();
            StatusMessage = "Your class schedule was saved privately to your account.";
        });
    }

    [RelayCommand]
    private async Task WithdrawApplicationAsync()
    {
        if (SelectedApplication is null) return;
        await RunAsync(async () =>
        {
            await _api.WithdrawApplicationAsync(SelectedApplication.Id, _lifetime.Token);
            await LoadApplicationsAsync();
            StatusMessage = "Application withdrawn.";
        });
    }

    [RelayCommand]
    private async Task LoadTaskApplicationsAsync()
    {
        if (SelectedOwnTask is null) return;
        await RunAsync(async () =>
        {
            var values = await _api.GetApplicationsForTaskAsync(SelectedOwnTask.Id, _lifetime.Token);
            Replace(TaskApplications, values);
        });
    }

    [RelayCommand]
    private async Task AcceptApplicationAsync()
    {
        if (SelectedOwnTask is null || SelectedApplication is null) return;
        await RespondToApplicationAsync(true);
    }

    [RelayCommand]
    private async Task DeclineApplicationAsync()
    {
        if (SelectedOwnTask is null || SelectedApplication is null) return;
        await RespondToApplicationAsync(false);
    }

    [RelayCommand]
    private async Task ConfirmAgreementAsync()
    {
        if (SelectedAgreement?.CurrentVersionId is not Guid versionId) return;
        await RunAsync(async () =>
        {
            var updated = await _api.ConfirmAgreementVersionAsync(SelectedAgreement.Id, versionId, _lifetime.Token);
            ReplaceAgreement(updated);
            StatusMessage = "Your agreement confirmation was recorded.";
        });
    }

    [RelayCommand]
    private async Task ProposeAgreementAsync()
    {
        if (SelectedAgreement is null) return;
        await RunAsync(async () =>
        {
            if (!decimal.TryParse(VersionFinalAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidOperationException("Enter the agreed amount.");
            var dueDate = ParseRequiredDate(VersionDueDate, "due date");
            var current = SelectedAgreement.Versions.LastOrDefault();
            var request = new AgreementVersionRequest(
                current?.Id, VersionDeliverables.Trim(), VersionTerms.Trim(), amount, current?.StartDate,
                dueDate, VersionPaymentArrangement.Trim(), null);
            var updated = await _api.ProposeAgreementVersionAsync(SelectedAgreement.Id, request, _lifetime.Token);
            ReplaceAgreement(updated);
            StatusMessage = "A new agreement version is ready for both participants to confirm.";
        });
    }

    [RelayCommand]
    private async Task CancelAgreementAsync()
    {
        if (SelectedAgreement is null) return;
        await RunAsync(async () =>
        {
            await _api.CancelAgreementAsync(SelectedAgreement.Id, new AgreementCancelRequest(AgreementCancellationReason.Trim()), _lifetime.Token);
            await LoadAgreementsAsync();
            StatusMessage = "The negotiating agreement was cancelled and the approved task reopened.";
        });
    }

    [RelayCommand]
    private async Task MarkDeliveredAsync()
    {
        if (SelectedAgreement is null) return;
        await UpdateAgreementAsync(() => _api.MarkDeliveredAsync(SelectedAgreement.Id, new MarkDeliveredRequest(null), _lifetime.Token), "Delivery marked. The poster can now record completion.");
    }

    [RelayCommand]
    private async Task RecordCompletionAsync()
    {
        if (SelectedAgreement is null) return;
        await UpdateAgreementAsync(() => _api.RecordCompletionAsync(SelectedAgreement.Id, new RecordCompletionRequest(null), _lifetime.Token), "Task completion recorded.");
    }

    [RelayCommand]
    private async Task MarkPaidAsync()
    {
        if (SelectedAgreement is null) return;
        await RunAsync(async () =>
        {
            if (!decimal.TryParse(PaymentAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidOperationException("Enter the amount paid.");
            var paidOn = ParseRequiredDate(PaymentDate, "payment date");
            await _api.MarkPaidAsync(SelectedAgreement.Id, new MarkPaidRequest(amount, paidOn, PaymentMethod, NullIfEmpty(PaymentNote)), _lifetime.Token);
            await LoadAgreementsAsync();
            StatusMessage = "Payment status recorded. Payment moves directly between the users.";
        });
    }

    [RelayCommand]
    private async Task ConfirmPaymentAsync()
    {
        if (SelectedAgreement is null) return;
        await RunAsync(async () =>
        {
            decimal? amount = ParseOptionalDecimal(PaymentAmount, "amount");
            await _api.ConfirmPaymentAsync(SelectedAgreement.Id, new ConfirmReceivedRequest(amount), _lifetime.Token);
            await LoadAgreementsAsync();
            StatusMessage = "Your payment response was recorded.";
        });
    }

    [RelayCommand]
    private async Task ReportPaymentNotReceivedAsync()
    {
        if (SelectedAgreement is null) return;
        await RunAsync(async () =>
        {
            await _api.ReportPaymentNotReceivedAsync(SelectedAgreement.Id, _lifetime.Token);
            await LoadAgreementsAsync();
            StatusMessage = "Your payment response was recorded.";
        });
    }

    [RelayCommand]
    private async Task SendMessageAsync()
    {
        if (SelectedConversation is null) return;
        await RunAsync(async () =>
        {
            var sent = await _api.SendMessageAsync(SelectedConversation.Id,
                new ConversationMessageRequest(MessageDraft.Trim()), _lifetime.Token);
            if (ConversationMessages.All(item => item.Id != sent.Id)) ConversationMessages.Add(sent);
            MessageDraft = string.Empty;
            await LoadConversationsAsync();
        });
    }

    [RelayCommand]
    private async Task CloseConversationAsync() => await SetConversationClosedAsync(true);

    [RelayCommand]
    private async Task ReopenConversationAsync() => await SetConversationClosedAsync(false);

    [RelayCommand]
    private async Task MarkAllNotificationsReadAsync()
    {
        await RunAsync(async () =>
        {
            await _api.MarkAllNotificationsReadAsync(_lifetime.Token);
            await LoadNotificationsAsync();
            StatusMessage = "Notifications marked as read.";
        });
    }

    [RelayCommand]
    private async Task OpenNotificationAsync(NotificationResponse? notification)
    {
        if (notification is null) return;
        await RunAsync(async () =>
        {
            await _api.MarkNotificationReadAsync(notification.Id, _lifetime.Token);
            await LoadNotificationsAsync();
        });
        if (notification.ConversationId is Guid conversationId)
        {
            await LoadPageAsync("Messages");
            SelectedConversation = Conversations.FirstOrDefault(item => item.Id == conversationId) ?? SelectedConversation;
        }
        else if (notification.AgreementId is Guid agreementId)
        {
            await LoadPageAsync("Agreements");
            SelectedAgreement = MyAgreements.FirstOrDefault(item => item.Id == agreementId) ?? SelectedAgreement;
        }
        else if (notification.TaskId is Guid taskId && CanPost && notification.LocalTarget == $"/tasks/{taskId}")
        {
            await LoadPageAsync("MyTasks");
            SelectedOwnTask = MyTasks.FirstOrDefault(item => item.Id == taskId);
        }
        else if (notification.TaskId is Guid browseTaskId && CanBrowse)
        {
            await LoadPageAsync("Browse");
            SelectedTask = BrowseTasks.FirstOrDefault(item => item.Id == browseTaskId) ?? SelectedTask;
        }
    }

    [RelayCommand]
    private void SelectRating(RatingStar? star)
    {
        if (star is not null) RatingOverall = star.Value;
    }

    private bool CanSubmitRating() => SelectedPendingRating is not null && RatingOverall is >= 1 and <= 5;

    [RelayCommand(CanExecute = nameof(CanSubmitRating))]
    private async Task SubmitRatingAsync()
    {
        if (SelectedPendingRating is not { } pending || !CanSubmitRating()) return;
        await RunAsync(async () =>
        {
            await _api.SubmitRatingAsync(pending.AgreementId, new SubmitRatingRequest(RatingOverall), _lifetime.Token);
            await LoadRatingsAsync();
            StatusMessage = "Rating submitted.";
        });
    }

    [RelayCommand]
    private async Task HideSelectedRatingAsync() => await ModerateSelectedRatingAsync(true);

    [RelayCommand]
    private async Task RestoreSelectedRatingAsync() => await ModerateSelectedRatingAsync(false);

    [RelayCommand]
    private async Task ReviewApproveAsync() => await ReviewTaskAsync("approve");
    [RelayCommand]
    private async Task ReviewRejectAsync() => await ReviewTaskAsync("reject");
    [RelayCommand]
    private async Task ReviewRequestChangesAsync() => await ReviewTaskAsync("request_changes");

    [RelayCommand]
    private async Task VerifyUserAsync() => await DecideUserAsync("approve");
    [RelayCommand]
    private async Task RejectUserAsync() => await DecideUserAsync("reject");
    [RelayCommand]
    private async Task RequestUserChangesAsync() => await DecideUserAsync("request_changes");

    private string GetLandingPage()
    {
        if (IsAdmin) return "Admin";
        if (CanBrowse) return "Browse";
        if (CanPost) return "MyTasks";
        return "Verification";
    }

    private async Task LoadPageAsync(string page)
    {
        if (page == "Browse" && !CanBrowse) page = GetLandingPage();

        ActivePage = page;
        PageTitle = page switch
        {
            "Browse" => "Browse tasks",
            "MyTasks" => "My posted tasks",
            "Applications" => "My applications",
            "Agreements" => "Agreements and payments",
            "Schedule" => "My class schedule",
            "PostTask" => "Post a task",
            "Admin" => "Administrator review",
            "Verification" => "Account verification",
            "Messages" => "Private messages",
            "Notifications" => "Notifications",
            "Ratings" => "Ratings and feedback",
            "Reports" => "My reports",
            "AdminReports" => "Report review",
            _ => "TaskMate",
        };
        OnPropertyChanged(nameof(IsBrowsePage));
        OnPropertyChanged(nameof(IsMyTasksPage));
        OnPropertyChanged(nameof(IsApplicationsPage));
        OnPropertyChanged(nameof(IsAgreementsPage));
        OnPropertyChanged(nameof(IsSchedulePage));
        OnPropertyChanged(nameof(IsPostTaskPage));
        OnPropertyChanged(nameof(IsAdminPage));
        OnPropertyChanged(nameof(IsVerificationPage));
        OnPropertyChanged(nameof(IsMessagesPage));
        OnPropertyChanged(nameof(IsNotificationsPage));
        OnPropertyChanged(nameof(IsRatingsPage));
        OnPropertyChanged(nameof(IsReportsPage));
        OnPropertyChanged(nameof(IsAdminReportsPage));
        ClearMessages();
        if (page != "Messages") StopMessagePolling();
        if (page != "Notifications") StopNotificationPolling();

        switch (page)
        {
            case "Browse": await LoadBrowseAsync(); break;
            case "MyTasks": await LoadMyTasksAsync(); break;
            case "Applications": await LoadApplicationsAsync(); break;
            case "Agreements": await LoadAgreementsAsync(); break;
            case "Schedule": await LoadMyScheduleAsync(); break;
            case "Admin": await LoadAdminAsync(); break;
            case "Verification": await LoadPrivateDetailsAsync(); break;
            case "Messages": await LoadConversationsAsync(); break;
            case "Notifications":
                await LoadNotificationsAsync();
                StartNotificationPolling();
                break;
            case "Ratings": await LoadRatingsAsync(); break;
            case "Reports": await LoadMyReportsAsync(); break;
            case "AdminReports": await LoadAdminReportsAsync(); break;
        }
    }

    private async Task LoadBrowseAsync()
    {
        await RunAsync(async () =>
        {
            Replace(BrowseTasks, await _api.BrowseAsync(SearchText, _lifetime.Token));
            if (BrowseTasks.Count == 0) SelectedTask = null;
            else if (SelectedTask is null || BrowseTasks.All(item => item.Id != SelectedTask.Id)) SelectedTask = BrowseTasks[0];
        });
    }

    private async Task LoadMyTasksAsync()
    {
        await RunAsync(async () =>
        {
            Replace(MyTasks, await _api.GetMyTasksAsync(_lifetime.Token));
            if (MyTasks.Count == 0) SelectedOwnTask = null;
            else if (SelectedOwnTask is null || MyTasks.All(item => item.Id != SelectedOwnTask.Id)) SelectedOwnTask = MyTasks[0];
            else SelectedOwnTask = MyTasks.First(item => item.Id == SelectedOwnTask.Id);
        });
    }

    private async Task LoadApplicationsAsync() => await RunAsync(async () =>
        Replace(MyApplications, await _api.GetMyApplicationsAsync(_lifetime.Token)));

    private async Task LoadAgreementsAsync() => await RunAsync(async () =>
    {
        Replace(MyAgreements, await _api.GetMyAgreementsAsync(_lifetime.Token));
        if (SelectedAgreement is null || MyAgreements.All(item => item.Id != SelectedAgreement.Id))
            SelectedAgreement = MyAgreements.FirstOrDefault();
    });

    private async Task LoadMyScheduleAsync() => await RunAsync(async () =>
    {
        Replace(ClassSchedule, await _api.GetMyScheduleAsync(_lifetime.Token));
        RefreshScheduleFit();
    });

    private async Task LoadAdminAsync() => await RunAsync(async () =>
    {
        Replace(AdminTasks, await _api.GetAdminTasksAsync(_lifetime.Token));
        Replace(AdminUsers, await _api.GetAdminUsersAsync(_lifetime.Token));
        if (AdminTasks.Count == 0) { SelectedAdminTask = null; SelectedAdminTaskDetail = null; }
        else if (SelectedAdminTask is null || AdminTasks.All(item => item.Id != SelectedAdminTask.Id)) SelectedAdminTask = AdminTasks[0];
        else SelectedAdminTask = AdminTasks.First(item => item.Id == SelectedAdminTask.Id);
    });

    private async Task LoadOwnTaskDetailsAsync(Guid taskId) => await RunAsync(async () =>
        SelectedOwnTaskDetail = await _api.GetMyTaskAsync(taskId, _lifetime.Token));

    private async Task LoadAdminTaskDetailsAsync(Guid taskId) => await RunAsync(async () =>
        SelectedAdminTaskDetail = await _api.GetAdminTaskAsync(taskId, _lifetime.Token));

    private TaskWriteRequest BuildTaskWriteRequest()
    {
        if (TaskScheduleOption is < (int)ScheduleOption.Fixed or > (int)ScheduleOption.ToBeDiscussed)
            throw new InvalidOperationException("Choose a schedule.");
        var budget = HasFixedBudget ? ParseOptionalDecimal(TaskBudgetText, "budget") : null;
        var duration = ParseOptionalDecimal(TaskDurationText, "duration");
        var deadline = ParseOptionalDate(TaskDeadlineText, "deadline");
        var start = HasFixedSchedule ? ParseOptionalTime(TaskScheduleStart, "start time") : null;
        var end = HasFixedSchedule ? ParseOptionalTime(TaskScheduleEnd, "end time") : null;
        var days = HasFixedSchedule ? TaskDays.Where(day => day.IsSelected).Select(day => day.Key).ToArray() : [];
        return new TaskWriteRequest(
            TaskTitle.Trim(), TaskCategory, TaskWorkType, TaskDescription.Trim(),
            NullIfEmpty(TaskRequiredActivities), NullIfEmpty(TaskDeliverables), duration,
            NullIfEmpty(TaskSkills), TaskComplexity, budget, TaskBudgetDiscussed,
            TaskPayTiming, NullIfEmpty(TaskPayTimingNote), TaskWorkMode,
            NeedsWorkplace ? NullIfEmpty(TaskWorkplaceName) : null,
            NeedsWorkplace ? NullIfEmpty(TaskWorkplaceAddress) : null, deadline,
            days, start, end, NullIfEmpty(TaskScheduleNote),
            TaskScheduleOption == (int)ScheduleOption.Flexible,
            TaskScheduleOption == (int)ScheduleOption.ToBeDiscussed,
            HasFixedSchedule ? TaskCanHoursChange : null);
    }

    private void ResetTaskForm()
    {
        EditingTaskId = null;
        TaskTitle = TaskDescription = TaskRequiredActivities = TaskDeliverables = TaskSkills = TaskDurationText = string.Empty;
        TaskBudgetText = TaskPayTimingNote = TaskDeadlineText = TaskScheduleNote = string.Empty;
        TaskWorkplaceName = TaskWorkplaceAddress = string.Empty;
        TaskComplexity = "medium";
        TaskBudgetDiscussed = false;
        TaskScheduleOption = -1;
        foreach (var day in TaskDays) day.IsSelected = false;
        TaskScheduleStart = "09:00";
        TaskScheduleEnd = "17:00";
        TaskCanHoursChange = null;
        HasExistingWorkDetails = false;
        SelectedCategoryOption = SelectedWorkTypeOption = SelectedWorkModeOption = SelectedPayTimingOption = null;
    }

    private void PopulateTaskForm(TaskDetailResponse detail)
    {
        TaskTitle = detail.Task.Title;
        TaskDescription = detail.Task.Description;
        TaskCategory = detail.Task.Category;
        TaskWorkType = detail.Task.WorkType;
        TaskWorkMode = detail.Task.WorkMode;
        TaskComplexity = detail.Complexity;
        TaskBudgetText = detail.Task.Budget?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        TaskBudgetDiscussed = detail.Task.BudgetToBeDiscussed;
        TaskPayTiming = detail.PayTiming ?? "to_be_discussed";
        TaskPayTimingNote = detail.PayTimingNote ?? string.Empty;
        TaskDurationText = detail.EstimatedDurationHours?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        TaskRequiredActivities = detail.RequiredActivities ?? string.Empty;
        TaskDeliverables = detail.Deliverables ?? string.Empty;
        TaskSkills = detail.SkillRequirements ?? string.Empty;
        HasExistingWorkDetails = detail.RequiredActivities is not null || detail.Deliverables is not null
            || detail.SkillRequirements is not null || detail.EstimatedDurationHours is not null;
        TaskDeadlineText = detail.Task.Deadline?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        foreach (var day in TaskDays) day.IsSelected = detail.ScheduleDays.Contains(day.Key);
        TaskScheduleStart = detail.ScheduleStartTime?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
        TaskScheduleEnd = detail.ScheduleEndTime?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
        TaskScheduleNote = detail.ScheduleNote ?? string.Empty;
        TaskScheduleOption = (int)(detail.ScheduleFlexible ? ScheduleOption.Flexible
            : detail.ScheduleToBeDiscussed ? ScheduleOption.ToBeDiscussed : ScheduleOption.Fixed);
        TaskCanHoursChange = detail.CanHoursChange;
        TaskWorkplaceName = detail.WorkplaceName ?? string.Empty;
        TaskWorkplaceAddress = detail.WorkplaceAddress ?? string.Empty;
        SelectedCategoryOption = Categories.FirstOrDefault(item => item.Key == TaskCategory);
        SelectedWorkTypeOption = WorkTypes.FirstOrDefault(item => item.Key == TaskWorkType);
        SelectedWorkModeOption = WorkModes.FirstOrDefault(item => item.Key == TaskWorkMode);
        SelectedPayTimingOption = PayTimings.FirstOrDefault(item => item.Key == TaskPayTiming);
    }

    private async Task LoadConversationsAsync() => await RunAsync(async () =>
    {
        Replace(Conversations, await _api.GetConversationsAsync(_lifetime.Token));
        if (Conversations.Count == 0)
        {
            SelectedConversation = null;
            ConversationMessages.Clear();
        }
        else if (SelectedConversation is null || Conversations.All(item => item.Id != SelectedConversation.Id))
        {
            SelectedConversation = Conversations[0];
        }
        else
        {
            SelectedConversation = Conversations.Single(item => item.Id == SelectedConversation.Id);
        }
    });

    private async Task LoadNotificationsAsync() => await RunAsync(async () =>
    {
        var summary = await _api.GetNotificationSummaryAsync(_lifetime.Token);
        UnreadNotificationCount = summary.UnreadCount;
        UnreadConversationCount = summary.UnreadConversationCount;
        Replace(NotificationItems, summary.Items);
    });

    private async Task LoadRatingsAsync() => await RunAsync(async () =>
    {
        Replace(PendingRatings, CanRate ? await _api.GetPendingRatingsAsync(_lifetime.Token) : []);
        if (IsAdmin) Replace(AdminRatings, await _api.GetAdminRatingsAsync(_lifetime.Token));
        if (PendingRatings.Count == 0) SelectedPendingRating = null;
        else if (SelectedPendingRating is null || PendingRatings.All(item => item.AgreementId != SelectedPendingRating.AgreementId))
            SelectedPendingRating = PendingRatings[0];
    });

    private async Task LoadAgreementRatingsAsync(Guid agreementId) => await RunAsync(async () =>
    {
        var ratings = await _api.GetRatingsForAgreementAsync(agreementId, _lifetime.Token);
        if (SelectedPendingRating?.AgreementId == agreementId) Replace(AgreementRatings, ratings);
    });

    private async Task LoadMyReportsAsync() => await RunAsync(async () =>
    {
        Replace(MyReports, CanReport ? await _api.GetMyReportsAsync(_lifetime.Token) : []);
        if (MyReports.Count == 0) { SelectedReport = null; ReportDetails = null; }
        else if (SelectedReport is null || MyReports.All(item => item.Id != SelectedReport.Id)) SelectedReport = MyReports[0];
        if (SelectedReport is not null && IsReportsPage) ReportDetails = await _api.GetReportAsync(SelectedReport.Id, _lifetime.Token);
    });

    private async Task LoadAdminReportsAsync() => await RunAsync(async () =>
    {
        Replace(AdminReports, IsAdmin ? await _api.GetAdminReportsAsync(_lifetime.Token) : []);
        if (AdminReports.Count == 0) { SelectedAdminReport = null; ReportDetails = null; }
        else if (SelectedAdminReport is null || AdminReports.All(item => item.Id != SelectedAdminReport.Id)) SelectedAdminReport = AdminReports[0];
        if (SelectedAdminReport is not null && IsAdminReportsPage) ReportDetails = await _api.GetReportAsync(SelectedAdminReport.Id, _lifetime.Token);
    });

    private async Task LoadReportDetailsAsync(Guid reportId) => await RunAsync(async () =>
    {
        ReportDetails = await _api.GetReportAsync(reportId, _lifetime.Token);
        ReportStatementDraft = string.Empty;
    });

    private static IStorageProvider? GetStorageProvider() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;

    private void StartNotificationPolling()
    {
        StopNotificationPolling();
        if (!IsNotificationsPage || !IsSignedIn) return;
        var cancellation = new CancellationTokenSource();
        _notificationPolling = cancellation;
        _ = PollNotificationsAsync(cancellation.Token);
    }

    private void StopNotificationPolling()
    {
        _notificationPolling?.Cancel();
        _notificationPolling?.Dispose();
        _notificationPolling = null;
    }

    private async Task PollNotificationsAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_pollSeconds), cancellationToken);
                if (!IsNotificationsPage) return;
                var summary = await _api.GetNotificationSummaryAsync(cancellationToken);
                UnreadNotificationCount = summary.UnreadCount;
                UnreadConversationCount = summary.UnreadConversationCount;
                Replace(NotificationItems, summary.Items);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch { /* Poll errors are transient and notification bodies are never logged. */ }
        }
    }

    private async Task LoadConversationAsync(Guid id)
    {
        StopMessagePolling();
        await RunAsync(async () =>
        {
            var result = await _api.GetConversationAsync(id, _lifetime.Token);
            ConversationMessages.Clear();
            foreach (var message in result.Messages) ConversationMessages.Add(message);
            StartMessagePolling();
        });
    }

    private async Task SetConversationClosedAsync(bool closed)
    {
        if (SelectedConversation is null) return;
        await RunAsync(async () =>
        {
            await _api.SetConversationClosedAsync(SelectedConversation.Id, closed, _lifetime.Token);
            await LoadConversationsAsync();
            StatusMessage = closed ? "Conversation closed." : "Conversation reopened.";
        });
    }

    private void StartMessagePolling()
    {
        StopMessagePolling();
        if (!IsMessagesPage || SelectedConversation is null || !CanMessage) return;
        var cancellation = new CancellationTokenSource();
        _messagePolling = cancellation;
        _ = PollMessagesAsync(SelectedConversation.Id, cancellation.Token);
    }

    private void StopMessagePolling()
    {
        _messagePolling?.Cancel();
        _messagePolling?.Dispose();
        _messagePolling = null;
    }

    private async Task PollMessagesAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(_pollSeconds), cancellationToken);
                if (SelectedConversation?.Id != conversationId || !IsMessagesPage) return;
                var after = ConversationMessages.LastOrDefault()?.CreatedAt;
                var updates = await _api.GetMessageUpdatesAsync(conversationId, after, cancellationToken);
                foreach (var message in updates)
                    if (ConversationMessages.All(item => item.Id != message.Id)) ConversationMessages.Add(message);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch
            {
                // Poll errors are transient; message bodies and response payloads are never logged.
            }
        }
    }

    private async Task LoadPrivateDetailsAsync() => await RunAsync(async () =>
    {
        PrivateDetails = await _api.GetPrivateDetailsAsync(_lifetime.Token);
        PopulatePrivateDetails();
    });

    private async Task LoadAdminUserDetailsAsync(Guid userId) => await RunAsync(async () =>
        SelectedAdminUserDetails = await _api.GetAdminUserDetailsAsync(userId, _lifetime.Token));

    private void PopulatePrivateDetails()
    {
        if (PrivateDetails is null) return;
        PrivateIdNumber = PrivateDetails.IdNumber ?? PrivateDetails.EmployeeId ?? string.Empty;
        PrivateAffiliation = PrivateDetails.Affiliation ?? PrivateDetails.DepartmentUnit ?? string.Empty;
        PrivateOrganizationName = PrivateDetails.OrganizationName ?? string.Empty;
        PrivatePosition = PrivateDetails.Position ?? string.Empty;
        PrivateSupportingInfo = PrivateDetails.SupportingInfo ?? string.Empty;
        InstitutionalEmail = PrivateDetails.InstitutionalEmail ?? string.Empty;
    }

    private async Task LoadTaskDetailAsync(Guid id)
    {
        await RunAsync(async () =>
        {
            SelectedTaskDetail = await _api.GetTaskAsync(id, _lifetime.Token);
            RefreshScheduleFit();
        });
    }

    private async Task RespondToApplicationAsync(bool accept)
    {
        await RunAsync(async () =>
        {
            await _api.RespondToApplicationAsync(SelectedOwnTask!.Id, SelectedApplication!.Id, accept, _lifetime.Token);
            await LoadTaskApplicationsAsync();
            await LoadAgreementsAsync();
            StatusMessage = accept ? "Application accepted. An agreement is ready to negotiate." : "Application declined.";
        });
    }

    private async Task UpdateAgreementAsync(Func<Task<System.Text.Json.JsonElement>> action, string success)
    {
        await RunAsync(async () =>
        {
            await action();
            await LoadAgreementsAsync();
            StatusMessage = success;
        });
    }

    private async Task ReviewTaskAsync(string decision)
    {
        if (SelectedAdminTask is null) return;
        await RunAsync(async () =>
        {
            await _api.ReviewTaskAsync(SelectedAdminTask.Id, new TaskReviewRequest(decision, NullIfEmpty(ReviewNote)), _lifetime.Token);
            await LoadAdminAsync();
            StatusMessage = "Task review decision recorded.";
        });
    }

    private async Task DecideUserAsync(string decision)
    {
        if (SelectedAdminUser is null) return;
        await RunAsync(async () =>
        {
            await _api.DecideUserVerificationAsync(SelectedAdminUser.Id, new VerificationDecisionRequest(decision, NullIfEmpty(ReviewNote)), _lifetime.Token);
            await LoadAdminAsync();
            StatusMessage = "Account verification decision recorded.";
        });
    }

    private async Task ModerateSelectedRatingAsync(bool hide)
    {
        if (SelectedAdminRating is null) return;
        await RunAsync(async () =>
        {
            await _api.ModerateRatingAsync(SelectedAdminRating.Id,
                new RatingModerationRequest(hide, NullIfEmpty(RatingModerationReason)), _lifetime.Token);
            await LoadRatingsAsync();
            StatusMessage = hide ? "Rating hidden from other users." : "Rating restored for eligible users.";
        });
    }

    private void ReplaceAgreement(AgreementResponse updated)
    {
        var index = -1;
        for (var i = 0; i < MyAgreements.Count; i++)
            if (MyAgreements[i].Id == updated.Id) { index = i; break; }
        if (index >= 0) MyAgreements[index] = updated;
        SelectedAgreement = updated;
    }

    private void RefreshScheduleFit()
    {
        var task = SelectedTaskDetail;
        if (task is null || task.Task.Status != "approved" || task.ScheduleFlexible || task.ScheduleToBeDiscussed
            || task.ScheduleStartTime is null || task.ScheduleEndTime is null)
        {
            HasScheduleConflicts = false;
            ScheduleFitMessage = "Check the task schedule with the poster before agreeing.";
            OnPropertyChanged(nameof(HasScheduleConflicts));
            OnPropertyChanged(nameof(ScheduleFitMessage));
            return;
        }

        var conflicts = ClassSchedule.Count(block => task.ScheduleDays.Contains(block.Day, StringComparer.OrdinalIgnoreCase)
            && block.StartTime < task.ScheduleEndTime.Value && task.ScheduleStartTime.Value < block.EndTime);
        HasScheduleConflicts = conflicts > 0;
        ScheduleFitMessage = conflicts > 0
            ? $"This work time overlaps {conflicts} saved class block(s). Review the schedule before applying."
            : "No overlap with your saved class schedule was found. Confirm all hours with the poster.";
        OnPropertyChanged(nameof(HasScheduleConflicts));
        OnPropertyChanged(nameof(ScheduleFitMessage));
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (Interlocked.Increment(ref _busyCount) == 1) IsBusy = true;
        ErrorMessage = string.Empty;
        try { await action(); }
        catch (TaskMateApiException exception) { ErrorMessage = exception.Message; }
        catch (HttpRequestException) { ErrorMessage = "The TaskMate API could not be reached."; }
        catch (TaskCanceledException) { ErrorMessage = "The request timed out. Check the API connection and try again."; }
        catch (InvalidOperationException exception) { ErrorMessage = exception.Message; }
        catch (FormatException exception) { ErrorMessage = exception.Message; }
        finally { IsBusy = Interlocked.Decrement(ref _busyCount) > 0; }
    }

    private void ClearMessages() { StatusMessage = string.Empty; ErrorMessage = string.Empty; }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? ParseOptionalDecimal(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var result))
            throw new FormatException($"Enter a valid {label} amount.");
        return result;
    }

    private static DateOnly? ParseOptionalDate(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!DateOnly.TryParse(value, CultureInfo.InvariantCulture, out var result))
            throw new FormatException($"Enter the {label} as YYYY-MM-DD.");
        return result;
    }

    private static DateOnly ParseRequiredDate(string value, string label) =>
        ParseOptionalDate(value, label) ?? throw new FormatException($"Enter the {label} as YYYY-MM-DD.");

    private static TimeOnly? ParseOptionalTime(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!TimeOnly.TryParse(value, CultureInfo.InvariantCulture, out var result))
            throw new FormatException($"Enter the {label} as HH:mm.");
        return result;
    }

    private static TimeOnly ParseRequiredTime(string value, string label) =>
        ParseOptionalTime(value, label) ?? throw new FormatException($"Enter the {label} as HH:mm.");

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }

    partial void OnSelectedTaskChanged(TaskSummaryResponse? value)
    {
        SelectedTaskDetail = null;
        if (value is not null && IsSignedIn) _ = LoadTaskDetailAsync(value.Id);
    }

    partial void OnSelectedOwnTaskChanged(TaskSummaryResponse? value)
    {
        TaskApplications.Clear();
        SelectedOwnTaskDetail = null;
        OnPropertyChanged(nameof(CanEditSelectedTask));
        if (value is not null && IsSignedIn)
        {
            _ = LoadTaskApplicationsAsync();
            _ = LoadOwnTaskDetailsAsync(value.Id);
        }
    }

    partial void OnSelectedAdminTaskChanged(AdminTaskQueueItem? value)
    {
        SelectedAdminTaskDetail = null;
        if (value is not null && IsAdmin) _ = LoadAdminTaskDetailsAsync(value.Id);
    }

    partial void OnSelectedAdminUserChanged(AdminUserQueueItem? value)
    {
        SelectedAdminUserDetails = null;
        if (value is not null && IsAdmin) _ = LoadAdminUserDetailsAsync(value.Id);
    }

    partial void OnSelectedConversationChanged(ConversationSummaryResponse? value)
    {
        ConversationMessages.Clear();
        if (value is not null && IsSignedIn && IsMessagesPage) _ = LoadConversationAsync(value.Id);
        else StopMessagePolling();
    }

    partial void OnSelectedPendingRatingChanged(PendingRatingResponse? value)
    {
        AgreementRatings.Clear();
        RatingOverall = 0;
        if (value is not null && IsSignedIn) _ = LoadAgreementRatingsAsync(value.AgreementId);
    }

    partial void OnRatingOverallChanged(int value)
    {
        foreach (var star in RatingStars) star.IsFilled = star.Value <= value;
    }

    partial void OnSelectedReportChanged(ReportSummaryResponse? value)
    {
        ReportDetails = null;
        if (value is not null && CanReport) _ = LoadReportDetailsAsync(value.Id);
    }

    partial void OnSelectedAdminReportChanged(ReportSummaryResponse? value)
    {
        ReportDetails = null;
        if (value is not null && IsAdmin) _ = LoadReportDetailsAsync(value.Id);
    }

    partial void OnCurrentUserChanged(CurrentUserResponse? value)
    {
        OnPropertyChanged(nameof(CurrentUserInitials));
        OnPropertyChanged(nameof(IsStudentAccount));
        OnPropertyChanged(nameof(IsFacultyAccount));
        OnPropertyChanged(nameof(IsOrganizationAccount));
        OnPropertyChanged(nameof(CanMessage));
        OnPropertyChanged(nameof(CanRate));
        OnPropertyChanged(nameof(CanReviewRatings));
        OnPropertyChanged(nameof(CanReport));
        OnPropertyChanged(nameof(CanEditSelectedTask));
    }

    partial void OnActivePageChanged(string value) => OnPropertyChanged(nameof(IsBrowsePage));
    partial void OnAuthModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsSignInMode));
        OnPropertyChanged(nameof(IsRegisterMode));
        OnPropertyChanged(nameof(IsVerifyMode));
    }
    partial void OnRegistrationTypeChanged(string value)
    {
        OnPropertyChanged(nameof(IsOrganizationRegistration));
        OnPropertyChanged(nameof(IsStudentRegistration));
        OnPropertyChanged(nameof(IsFacultyRegistration));
    }

    partial void OnSelectedAccountOptionChanged(TaskMateOption? value) { if (value is not null) RegistrationType = value.Key; }
    partial void OnSelectedCategoryOptionChanged(TaskMateOption? value) => TaskCategory = value?.Key ?? string.Empty;
    partial void OnSelectedWorkTypeOptionChanged(TaskMateOption? value) => TaskWorkType = value?.Key ?? string.Empty;
    partial void OnSelectedWorkModeOptionChanged(TaskMateOption? value) => TaskWorkMode = value?.Key ?? string.Empty;
    partial void OnSelectedPayTimingOptionChanged(TaskMateOption? value) => TaskPayTiming = value?.Key ?? string.Empty;
    partial void OnSelectedScheduleDayOptionChanged(TaskMateOption? value) { if (value is not null) ScheduleDay = value.Key; }
    partial void OnSelectedPaymentMethodOptionChanged(TaskMateOption? value) { if (value is not null) PaymentMethod = value.Key; }
    partial void OnSelectedReportTypeOptionChanged(TaskMateOption? value) { }
    partial void OnEditingTaskIdChanged(Guid? value) => OnPropertyChanged(nameof(TaskSubmitButtonText));
}
