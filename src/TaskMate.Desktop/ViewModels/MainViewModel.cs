using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Converters;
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
    public static readonly FuncValueConverter<int, bool> EmptyListConverter = new(count => count == 0);

    private enum ScheduleOption { Fixed, Flexible, ToBeDiscussed }

    private readonly TaskMateApiClient _api = new();
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _messagePolling;
    private CancellationTokenSource? _notificationPolling;
    private int _pollSeconds = 15;
    private int _busyCount;
    private int _applicationLoadVersion;
    private bool _hasLoadedApplications;
    private string[] _reportEvidenceExtensions = ["jpg", "jpeg", "png", "pdf"];
    private int _reportEvidenceMaxFiles = 5;
    private long _reportEvidenceMaxBytes = 5_242_880;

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
    public ObservableCollection<BrowseTaskCard> BrowseTasks { get; } = [];
    public ObservableCollection<TaskSummaryResponse> MyTasks { get; } = [];
    public ObservableCollection<TaskApplicationResponse> MyApplications { get; } = [];
    public ObservableCollection<TaskApplicationResponse> TaskApplications { get; } = [];
    public ObservableCollection<AgreementResponse> MyAgreements { get; } = [];
    public ObservableCollection<ClassScheduleResponse> ClassSchedule { get; } = [];
    public ObservableCollection<AdminTaskQueueItem> AdminTasks { get; } = [];
    public ObservableCollection<AdminTaskQueueItem> ReviewedAdminTasks { get; } = [];
    public ObservableCollection<AdminUserQueueItem> AdminUsers { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowConnectionStatus))]
    private string apiStatus = "Checking API…";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowConnectionStatus))]
    private string databaseStatus = "Waiting for API";
    [ObservableProperty] private string statusMessage = string.Empty;
    [ObservableProperty] private string errorMessage = string.Empty;
    [ObservableProperty] private bool isBusy;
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanApplyToSelectedTask)),
        NotifyPropertyChangedFor(nameof(ShowsDetailView))]
    private bool isDetailOpen;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsDetailView))]
    private bool isAgreementTermsEditorOpen;
    [ObservableProperty] private bool isAgreementWorkEditorOpen;
    private AgreementVersionResponse? agreementTermsBaseVersion;
    [ObservableProperty] private string pageTitle = "Browse tasks";
    [ObservableProperty] private Guid? editingTaskId;
    [ObservableProperty] private string authMode = "SignIn";
    [ObservableProperty] private string loginEmail = string.Empty;
    [ObservableProperty] private string loginPassword = string.Empty;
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnreadNotifications)),
        NotifyPropertyChangedFor(nameof(NotificationButtonLabel)), NotifyPropertyChangedFor(nameof(NotificationBadgeText))]
    private int unreadNotificationCount;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasUnreadConversations))] private int unreadConversationCount;
    [ObservableProperty] private bool isDarkMode;
    [ObservableProperty] private string privateIdNumber = string.Empty;
    [ObservableProperty] private string privateAffiliation = string.Empty;
    [ObservableProperty] private string privateOrganizationName = string.Empty;
    [ObservableProperty] private string privatePosition = string.Empty;
    [ObservableProperty] private string privateSupportingInfo = string.Empty;
    [ObservableProperty] private PrivateAccountDetailsResponse? privateDetails;
    [ObservableProperty] private string searchText = string.Empty;
    [ObservableProperty] private BrowseTaskCard? selectedTask;
    [ObservableProperty] private TaskDetailResponse? selectedTaskDetail;
    [ObservableProperty] private string applicationMessage = string.Empty;
    [ObservableProperty] private string applicationErrorMessage = string.Empty;
    [ObservableProperty] private string proposedAmountText = string.Empty;
    [ObservableProperty] private bool checkedVerificationBadge;
    [ObservableProperty] private bool checkedRatingSummary;
    [ObservableProperty] private TaskSummaryResponse? selectedOwnTask;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAcceptApplication)), NotifyPropertyChangedFor(nameof(CanEditSelectedTask))]
    private TaskDetailResponse? selectedOwnTaskDetail;
    [ObservableProperty] private ConversationSummaryResponse? selectedConversation;
    [ObservableProperty] private ConversationMessageResponse? selectedConversationMessage;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanAcceptApplication)),
        NotifyPropertyChangedFor(nameof(CanDeclineApplication))]
    private TaskApplicationResponse? selectedApplication;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanWithdrawMyApplication))]
    private TaskApplicationResponse? selectedMyApplication;
    [ObservableProperty]
    private AgreementResponse? selectedAgreement;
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
    [ObservableProperty] private DateTime? taskDeadline;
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
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReviewSelectedAdminTask))]
    private TaskDetailResponse? selectedAdminTaskDetail;
    [ObservableProperty] private AdminUserQueueItem? selectedAdminUser;
    [ObservableProperty] private PrivateAccountDetailsResponse? selectedAdminUserDetails;
    [ObservableProperty] private string agreementCancellationReason = string.Empty;
    [ObservableProperty] private string versionDeliverables = string.Empty;
    [ObservableProperty] private string versionTerms = string.Empty;
    [ObservableProperty] private string versionFinalAmount = string.Empty;
    [ObservableProperty] private DateTime? versionDueDate;
    [ObservableProperty] private string versionPaymentArrangement = string.Empty;
    [ObservableProperty] private string paymentAmount = string.Empty;
    [ObservableProperty] private DateTime? paymentDate;
    [ObservableProperty] private string paymentMethod = string.Empty;
    [ObservableProperty] private string paymentNote = string.Empty;
    [ObservableProperty] private bool confirmPaymentReceived;

    public bool IsSignedIn => CurrentUser is not null;
    public bool HasBrowseTasks => BrowseTasks.Count > 0;
    public bool HasMyApplications => MyApplications.Count > 0;
    public bool CanApplyToSelectedTask => IsDetailOpen && IsBrowsePage && CanApply
        && _hasLoadedApplications && SelectedTask is { Application: null };
    public bool CanWithdrawMyApplication => SelectedMyApplication?.Status == "pending";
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
    public string NotificationBadgeText => UnreadNotificationCount > 99 ? "99+" : UnreadNotificationCount.ToString(CultureInfo.CurrentCulture);
    public string NotificationButtonLabel => HasUnreadNotifications ? $"Notifications ({UnreadNotificationCount} unread)" : "Notifications";
    public bool HasUnreadConversations => UnreadConversationCount > 0;
    public bool CanBrowse => CurrentUser?.CanBrowse == true;
    public bool CanApply => CurrentUser?.CanApply == true;
    public bool CanPost => CurrentUser?.CanPost == true;
    public bool IsPosterVerificationPending => CurrentUser is
        { IsAdministrator: false, AccountType: "FacultyStaff" or "Organization", VerificationStatus: "Pending" };
    public bool CanMessage => CurrentUser?.IsAdministrator != true
        && string.Equals(CurrentUser?.VerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase);
    public bool CanRate => CanMessage;
    public bool CanReviewRatings => CanRate || IsAdmin;
    public bool CanReport => CanMessage;
    public bool CanEditSelectedTask => CanPost && SelectedOwnTaskDetail?.Task.Status is "approved" or "rejected" or "changes_requested";
    public bool CanAcceptApplication => CanDeclineApplication && SelectedOwnTaskDetail?.Task.Status == "approved";
    public bool CanDeclineApplication => CanPost && SelectedApplication is { Status: "pending" } item && item.TaskId == SelectedOwnTask?.Id;
    public TaskApplicationResponse? AcceptedTaskApplication => SelectedOwnTask is { } task
        ? TaskApplications.FirstOrDefault(item => item.TaskId == task.Id && item.Status == "accepted") : null;
    public bool CanOpenApplicantAgreement => CanPost && AcceptedTaskApplication is not null;
    public bool ShowsDetailView => IsDetailOpen && !IsAgreementTermsEditorOpen;
    public bool IsAgreementNegotiating => SelectedAgreement?.Status == "negotiating";
    public bool IsAgreementLocked => SelectedAgreement?.Status == "agreed";
    private bool IsAgreementPoster => CurrentUser is { IsAdministrator: false } user && user.Id == SelectedAgreement?.PosterId;
    private bool IsAgreementStudent => CurrentUser is { IsAdministrator: false } user && user.Id == SelectedAgreement?.StudentId;
    public AgreementVersionResponse? CurrentAgreementVersion =>
        SelectedAgreement is { CurrentVersionId: Guid id } agreement ? agreement.Versions.FirstOrDefault(item => item.Id == id) : null;
    public IEnumerable<AgreementVersionResponse> PreviousAgreementVersions =>
        SelectedAgreement is { } agreement ? agreement.Versions.Where(item => item.Id != agreement.CurrentVersionId) : [];
    public bool HasPreviousAgreementVersions => PreviousAgreementVersions.Any();
    private bool HasConfirmedCurrentTerms => CurrentUser is { } user && CurrentAgreementVersion?.ConfirmedBy.Contains(user.Id) == true;
    public bool CanProposeAgreement => IsAgreementNegotiating && CanMessage && (IsAgreementPoster || IsAgreementStudent);
    public bool CanConfirmAgreement => CanProposeAgreement && CurrentAgreementVersion is not null && !HasConfirmedCurrentTerms;
    public bool NeedsInitialAgreementTerms => IsAgreementNegotiating && CurrentAgreementVersion is null;
    public bool CanMarkDelivered => IsAgreementLocked && IsAgreementStudent
        && SelectedAgreement?.Completion is not ({ DeliveredAt: not null } or { CompletedAt: not null });
    public bool CanRecordCompletion => IsAgreementLocked && IsAgreementPoster && SelectedAgreement?.Completion?.CompletedAt is null;
    private PaymentEventResponse? LatestPaymentEvent => SelectedAgreement?.PaymentEvents.OrderByDescending(item => item.CreatedAt).FirstOrDefault();
    private bool IsPaymentSettled => LatestPaymentEvent is { Event: "confirmed_received", Amount: { } amount }
        && CurrentAgreementVersion?.FinalAmount == amount;
    public bool CanRecordPayment => IsAgreementLocked && IsAgreementPoster && !IsPaymentSettled;
    public bool CanRespondToPayment => IsAgreementLocked && IsAgreementStudent && LatestPaymentEvent?.Event == "marked_paid";
    public string AgreementNextStep
    {
        get
        {
            if (NeedsInitialAgreementTerms) return "Review the task details and send a proposal for the other participant to confirm.";
            if (IsAgreementNegotiating)
                return HasConfirmedCurrentTerms
                    ? "Your confirmation is saved. Waiting for the other participant to confirm these terms."
                    : "Review the current terms and confirm them when you’re ready.";
            if (IsAgreementLocked)
            {
                if (SelectedAgreement?.Completion?.CompletedAt is not null) return "This task is complete. You can leave a rating in Ratings & feedback.";
                if (SelectedAgreement?.Completion?.DeliveredAt is not null) return "The work was marked delivered. The poster can review it and record completion.";
                return "Both participants confirmed the terms. The student can mark the work delivered when it’s ready.";
            }
            return string.Empty;
        }
    }
    public string TaskSubmitButtonText => EditingTaskId is null ? "Submit for administrator review" : "Resubmit changes for review";
    public bool IsSignInMode => AuthMode == "SignIn";
    public bool IsRegisterMode => AuthMode == "Register";
    public bool IsVerifyMode => AuthMode == "Verify";
    public bool IsBrowsePage => ActivePage == "Browse";
    public bool IsMyTasksPage => ActivePage == "MyTasks";
    public bool IsApplicationsPage => ActivePage == "Applications";
    public bool IsAgreementsPage => ActivePage == "Agreements";
    public bool IsSchedulePage => ActivePage == "Schedule";
    public bool IsSettingsPage => ActivePage == "Settings";
    public bool IsPostTaskPage => ActivePage == "PostTask";
    public bool IsAdminPage => ActivePage == "Admin";
    public bool CanReviewSelectedAdminTask => SelectedAdminTaskDetail?.Task.Status == "pending_review";
    public bool IsVerificationPage => ActivePage == "Verification";
    public bool IsMessagesPage => ActivePage == "Messages";
    public bool IsNotificationsPage => ActivePage == "Notifications";
    public bool IsRatingsPage => ActivePage == "Ratings";
    public bool IsReportsPage => ActivePage == "Reports";
    public bool IsAdminReportsPage => ActivePage == "AdminReports";
    public bool HasScheduleConflicts { get; private set; }
    public string ScheduleFitMessage { get; private set; } = "Save your classes to compare fixed work hours.";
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
            ApplyRegistrationConfiguration(configuration);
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
    private void ShowSignIn() { ResetRegistrationPasswords(); AuthMode = "SignIn"; ClearMessages(); }

    [RelayCommand]
    private void ShowVerification()
    {
        ResetRegistrationPasswords();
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
            StartNotificationPolling();
            LoginPassword = string.Empty;
            StatusMessage = $"Welcome, {token.User.Name}.";
            await LoadPageAsync(GetLandingPage());
            if (token.User.AccountType == "Student") await LoadMyScheduleAsync();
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
    private async Task RefreshVerificationStatusAsync()
    {
        if (!IsPosterVerificationPending) return;

        var session = AccessToken;
        await RunAsync(async () =>
        {
            var account = await _api.GetMeAsync(_lifetime.Token);
            if (session != AccessToken) return;

            CurrentUser = account;
            if (PrivateDetails is { } details)
                PrivateDetails = details with { VerificationStatus = account.VerificationStatus };

            StatusMessage = account.CanPost ? "Your account is verified. You can now post a task."
                : IsPosterVerificationPending ? "Your account is still awaiting administrator verification."
                : "Your account verification status was updated. Check Account verification in Settings.";
        });
    }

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
        BackToList();
        LoginEmail = LoginPassword = string.Empty;
        ResetTaskForm();
        BrowseTasks.Clear();
        SelectedTask = null;
        ClearApplicationDraft();
        MyTasks.Clear();
        MyApplications.Clear();
        SelectedMyApplication = null;
        _hasLoadedApplications = false;
        _applicationLoadVersion++;
        OnPropertyChanged(nameof(HasBrowseTasks));
        OnPropertyChanged(nameof(HasMyApplications));
        MyAgreements.Clear();
        ClassSchedule.Clear();
        Conversations.Clear();
        ConversationMessages.Clear();
        NotificationItems.Clear();
        UnreadNotificationCount = UnreadConversationCount = 0;
        PendingRatings.Clear();
        SelectedPendingRating = null;
        AgreementRatings.Clear();
        AdminRatings.Clear();
        AdminTasks.Clear();
        ReviewedAdminTasks.Clear();
        AdminUsers.Clear();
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
    private async Task OpenTaskApplicationAsync()
    {
        if (SelectedTask?.Application is not { } application || !CanApply) return;
        await LoadPageAsync("Applications");
        OpenDetails(MyApplications.FirstOrDefault(item => item.Id == application.Id));
    }

    [RelayCommand]
    private void OpenDetails(object? item)
    {
        switch (ActivePage, item)
        {
            case ("Browse", BrowseTaskCard task): SelectedTask = task; break;
            case ("MyTasks", TaskSummaryResponse task): SelectedOwnTask = task; break;
            case ("Applications", TaskApplicationResponse application): SelectedMyApplication = application; break;
            case ("Agreements", AgreementResponse agreement): SelectedAgreement = agreement; break;
            case ("Messages", ConversationSummaryResponse conversation): SelectedConversation = conversation; break;
            case ("Reports", ReportSummaryResponse report): SelectedReport = report; break;
            case ("AdminReports", ReportSummaryResponse report): SelectedAdminReport = report; break;
            case ("Ratings", PendingRatingResponse rating): SelectedPendingRating = rating; break;
            case ("Ratings", RatingResponse rating): SelectedAdminRating = rating; break;
            case ("Admin", AdminTaskQueueItem task): SelectedAdminTask = task; break;
            case ("Admin", AdminUserQueueItem user): SelectedAdminUser = user; break;
            default: return;
        }
        IsDetailOpen = true;
    }

    [RelayCommand]
    private void BackToList()
    {
        IsAgreementTermsEditorOpen = false;
        IsDetailOpen = false;
        ClearMessages();
        SelectedTask = null;
        SelectedOwnTask = null;
        SelectedApplication = null;
        SelectedMyApplication = null;
        SelectedAgreement = null;
        SelectedConversation = null;
        SelectedConversationMessage = null;
        MessageDraft = string.Empty;
        StopMessagePolling();
        SelectedReport = null;
        SelectedAdminReport = null;
        SelectedPendingRating = null;
        SelectedAdminRating = null;
        SelectedAdminTask = null;
        SelectedAdminUser = null;
        ReviewNote = string.Empty;
    }

    [RelayCommand]
    private async Task ShowAgreementsAsync() => await LoadPageAsync("Agreements");
    [RelayCommand]
    private async Task ShowScheduleAsync()
    {
        if (CanApply) await LoadPageAsync("Schedule");
    }
    [RelayCommand]
    private async Task ShowSettingsAsync() => await LoadPageAsync("Settings");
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
        await OpenReportFormAsync();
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
        await OpenReportFormAsync();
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
        await OpenReportFormAsync();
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
        await OpenReportFormAsync();
    }

    private async Task OpenReportFormAsync()
    {
        ReportDescription = string.Empty;
        await LoadPageAsync("Reports");
        IsDetailOpen = true;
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
            OpenDetails(MyReports.FirstOrDefault(item => item.Id == reportId));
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
    private async Task RefreshAsync()
    {
        await LoadPageAsync(ActivePage, keepDetails: true);
        if (IsMessagesPage && IsDetailOpen && SelectedConversation is { } conversation)
            await LoadConversationAsync(conversation.Id);
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (SelectedTask is not { } task || !CanApplyToSelectedTask || CurrentUser is not { } student) return;
        StatusMessage = string.Empty;
        await RunAsync(async () =>
        {
            var message = ApplicationMessage.Trim();
            if (message.Length == 0)
                throw new InvalidOperationException("Write a short message to the poster before applying.");
            if (!CheckedVerificationBadge || !CheckedRatingSummary)
                throw new InvalidOperationException("Review the poster’s verification status and rating summary, then check both boxes.");

            var amount = ParseOptionalDecimal(ProposedAmountText, "proposed");
            if (amount < 0)
                throw new InvalidOperationException("Enter a proposed amount of zero or more, or leave it blank.");

            var application = await _api.ApplyAsync(task.Id, new ApplyToTaskRequest(message, amount,
                CheckedVerificationBadge, CheckedRatingSummary), _lifetime.Token);
            if (CurrentUser?.Id != student.Id) return;

            SaveApplicationLocally(application);
            if (SelectedTask?.Id == task.Id) ClearApplicationDraft();
        }, message =>
        {
            if (CurrentUser?.Id == student.Id && SelectedTask?.Id == task.Id)
                ApplicationErrorMessage = message;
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
        if (SelectedMyApplication is not { Status: "pending" } application || CurrentUser is not { } student) return;
        await RunAsync(async () =>
        {
            await _api.WithdrawApplicationAsync(application.Id, _lifetime.Token);
            if (CurrentUser?.Id == student.Id) SaveApplicationLocally(application with { Status = "withdrawn" });
        });
    }

    [RelayCommand]
    private async Task LoadTaskApplicationsAsync()
    {
        if (SelectedOwnTask is not { } task) return;
        await RunAsync(async () =>
        {
            var values = await _api.GetApplicationsForTaskAsync(task.Id, _lifetime.Token);
            if (SelectedOwnTask?.Id != task.Id) return;
            var applicationId = SelectedApplication?.Id;
            Replace(TaskApplications, values);
            SelectedApplication = FindSelection(TaskApplications, applicationId, item => item.Id);
            NotifyAcceptedTaskApplicationChanged();
        });
    }

    [RelayCommand]
    private async Task AcceptApplicationAsync()
    {
        if (!CanAcceptApplication) return;
        await RespondToApplicationAsync(true);
    }

    [RelayCommand]
    private async Task DeclineApplicationAsync()
    {
        if (!CanDeclineApplication) return;
        await RespondToApplicationAsync(false);
    }

    [RelayCommand]
    private async Task OpenApplicantAgreementAsync()
    {
        if (!CanOpenApplicantAgreement || AcceptedTaskApplication is not { } application) return;
        await OpenAgreementForApplicationAsync(application.Id);
    }

    private async Task OpenAgreementForApplicationAsync(Guid applicationId)
    {
        await LoadPageAsync("Agreements");
        if (!IsAgreementsPage) return;
        var agreement = MyAgreements.FirstOrDefault(item => item.ApplicationId == applicationId && item.Status != "cancelled");
        if (agreement is not null) OpenDetails(agreement);
        else if (ErrorMessage.Length == 0)
            ErrorMessage = "The agreement could not be found. Refresh this page to check for it again.";
    }

    [RelayCommand]
    private async Task RefreshSelectedAgreementAsync()
    {
        if (SelectedAgreement is not { } agreement) return;
        await RunAsync(async () => ReplaceAgreement(await _api.GetAgreementAsync(agreement.Id, _lifetime.Token)));
    }

    [RelayCommand]
    private async Task ConfirmAgreementAsync()
    {
        if (!CanConfirmAgreement || SelectedAgreement is not { CurrentVersionId: Guid versionId } agreement) return;
        await RunAsync(async () =>
        {
            AgreementResponse updated;
            try
            {
                updated = await _api.ConfirmAgreementVersionAsync(agreement.Id, versionId, _lifetime.Token);
            }
            catch (TaskMateApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                updated = await _api.GetAgreementAsync(agreement.Id, _lifetime.Token);
                ReplaceAgreement(updated);
                if (SelectedAgreement?.Id != agreement.Id) return;
                if (updated.CurrentVersionId != versionId && updated.Status == "negotiating")
                {
                    ErrorMessage = "The terms changed. Review the latest terms before confirming.";
                    return;
                }
                if (updated.Status != "agreed" || updated.CurrentVersionId != versionId) throw;
            }
            ReplaceAgreement(updated);
        });
    }

    [RelayCommand]
    private async Task OpenAgreementTermsEditorAsync()
    {
        if (!IsAgreementsPage || !IsDetailOpen || !CanProposeAgreement || SelectedAgreement is not { } agreement) return;
        ClearMessages();
        await RunAsync(async () =>
        {
            var updated = await _api.GetAgreementAsync(agreement.Id, _lifetime.Token);
            if (!IsAgreementsPage || !IsDetailOpen || SelectedAgreement?.Id != updated.Id) return;
            ReplaceAgreement(updated);
            if (!CanProposeAgreement) return;

            var current = CurrentAgreementVersion;
            var draft = updated.InitialDraft;
            var usesLegacyApi = current is null && draft is null;
            if (usesLegacyApi)
            {
                if (!IsAgreementPoster)
                    throw new InvalidOperationException("Ask the poster to propose terms, or restart the local API from the current TaskMate project.");
                var posting = await _api.GetMyTaskAsync(updated.TaskId, _lifetime.Token);
                var amount = posting.Task.Budget;
                if (posting.Task.BudgetToBeDiscussed)
                {
                    var applications = await _api.GetApplicationsForTaskAsync(updated.TaskId, _lifetime.Token);
                    amount = applications.FirstOrDefault(item => item.Id == updated.ApplicationId)?.ProposedAmount;
                }
                if (!IsAgreementsPage || !IsDetailOpen || SelectedAgreement?.Id != updated.Id
                    || SelectedAgreement.CurrentVersionId is not null || !CanProposeAgreement) return;
                draft = AgreementDraftResponse.FromPosting(posting.Task.Description, posting.Deliverables, posting.RequiredActivities,
                    amount, posting.Task.Deadline, posting.Task.PayTimingToBeDiscussed ? null : posting.Task.PayTimingLabel,
                    posting.PayTimingNote);
            }

            agreementTermsBaseVersion = current;
            VersionFinalAmount = (current?.FinalAmount ?? draft?.FinalAmount)?.ToString("G29", CultureInfo.InvariantCulture) ?? string.Empty;
            VersionDueDate = (current?.DueDate ?? draft?.DueDate)?.ToDateTime(TimeOnly.MinValue);
            VersionDeliverables = current?.Deliverables ?? draft?.Deliverables ?? string.Empty;
            VersionTerms = current is { HasAdditionalTerms: true } ? current.Terms : draft?.Terms ?? string.Empty;
            VersionPaymentArrangement = current?.PaymentArrangement ?? draft?.PaymentArrangement ?? string.Empty;
            IsAgreementWorkEditorOpen = false;
            IsAgreementTermsEditorOpen = true;
        });
    }

    [RelayCommand]
    private void CloseAgreementTermsEditor()
    {
        IsAgreementTermsEditorOpen = false;
        ClearMessages();
    }

    [RelayCommand]
    private async Task ProposeAgreementAsync()
    {
        if (!IsAgreementTermsEditorOpen || !CanProposeAgreement || SelectedAgreement is not { } agreement) return;
        await RunAsync(async () =>
        {
            if (!decimal.TryParse(VersionFinalAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidOperationException("Enter the agreed amount.");
            var dueDate = RequireDate(VersionDueDate, "due date");
            var work = VersionDeliverables.Trim();
            var terms = NullIfEmpty(VersionTerms) ?? (agreement.AcceptsOptionalTerms ? null : work);
            var request = new AgreementVersionRequest(
                agreementTermsBaseVersion?.Id, work, terms, amount, agreementTermsBaseVersion?.StartDate,
                dueDate, VersionPaymentArrangement.Trim(), null);
            var updated = await _api.ProposeAgreementVersionAsync(agreement.Id, request, _lifetime.Token);
            ReplaceAgreement(updated);
            if (SelectedAgreement?.Id == agreement.Id) IsAgreementTermsEditorOpen = false;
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
        if (!CanMarkDelivered || SelectedAgreement is not { } agreement) return;
        await UpdateAgreementAsync(agreement.Id, () => _api.MarkDeliveredAsync(agreement.Id, new MarkDeliveredRequest(null), _lifetime.Token));
    }

    [RelayCommand]
    private async Task RecordCompletionAsync()
    {
        if (!CanRecordCompletion || SelectedAgreement is not { } agreement) return;
        await UpdateAgreementAsync(agreement.Id, () => _api.RecordCompletionAsync(agreement.Id, new RecordCompletionRequest(null), _lifetime.Token));
    }

    [RelayCommand]
    private async Task MarkPaidAsync()
    {
        if (!CanRecordPayment || SelectedAgreement is not { } agreement) return;
        await UpdateAgreementAsync(agreement.Id, () =>
        {
            if (!decimal.TryParse(PaymentAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                throw new InvalidOperationException("Enter the amount paid.");
            var paidOn = RequireDate(PaymentDate, "payment date");
            return _api.MarkPaidAsync(agreement.Id, new MarkPaidRequest(amount, paidOn, PaymentMethod, NullIfEmpty(PaymentNote)), _lifetime.Token);
        });
    }

    [RelayCommand]
    private async Task ConfirmPaymentAsync()
    {
        if (!CanRespondToPayment || SelectedAgreement is not { } agreement) return;
        await UpdateAgreementAsync(agreement.Id, () =>
        {
            decimal? amount = ParseOptionalDecimal(PaymentAmount, "amount");
            return _api.ConfirmPaymentAsync(agreement.Id, new ConfirmReceivedRequest(amount), _lifetime.Token);
        });
    }

    [RelayCommand]
    private async Task ReportPaymentNotReceivedAsync()
    {
        if (!CanRespondToPayment || SelectedAgreement is not { } agreement) return;
        await UpdateAgreementAsync(agreement.Id, () => _api.ReportPaymentNotReceivedAsync(agreement.Id, _lifetime.Token));
    }

    [RelayCommand]
    private async Task SendMessageAsync()
    {
        if (SelectedConversation is not { IsClosed: false } conversation || string.IsNullOrWhiteSpace(MessageDraft)) return;
        await RunAsync(async () =>
        {
            var sent = await _api.SendMessageAsync(conversation.Id,
                new ConversationMessageRequest(MessageDraft.Trim()), _lifetime.Token);
            if (!IsMessagesPage || SelectedConversation?.Id != conversation.Id) return;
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
            OpenDetails(Conversations.FirstOrDefault(item => item.Id == conversationId));
        }
        else if (notification.ReportId is Guid reportId)
        {
            await LoadPageAsync(IsAdmin ? "AdminReports" : "Reports");
            OpenDetails((IsAdmin ? AdminReports : MyReports).FirstOrDefault(item => item.Id == reportId));
        }
        else if (notification.AgreementId is Guid agreementId)
        {
            await LoadPageAsync("Agreements");
            OpenDetails(MyAgreements.FirstOrDefault(item => item.Id == agreementId));
        }
        else if (notification.TaskId is Guid taskId && CanPost && notification.LocalTarget == $"/tasks/{taskId}")
        {
            await LoadPageAsync("MyTasks");
            OpenDetails(MyTasks.FirstOrDefault(item => item.Id == taskId));
        }
        else if (notification.ApplicationId is Guid applicationId && CanApply)
        {
            await LoadPageAsync("Applications");
            OpenDetails(MyApplications.FirstOrDefault(item => item.Id == applicationId));
        }
        else if (notification.TaskId is Guid browseTaskId && CanBrowse)
        {
            await LoadPageAsync("Browse");
            OpenDetails(BrowseTasks.FirstOrDefault(item => item.Id == browseTaskId));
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

    private async Task LoadPageAsync(string page, bool keepDetails = false)
    {
        if (page == "Browse" && !CanBrowse) page = GetLandingPage();

        if (!keepDetails || page != ActivePage) BackToList();
        ActivePage = page;
        PageTitle = page switch
        {
            "Browse" => "Browse tasks",
            "MyTasks" => "My posted tasks",
            "Applications" => "My applications",
            "Agreements" => "Agreements and payments",
            "Schedule" => "My class schedule",
            "Settings" => "Settings",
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
        OnPropertyChanged(nameof(IsSettingsPage));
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
            case "Notifications": await LoadNotificationsAsync(); break;
            case "Ratings": await LoadRatingsAsync(); break;
            case "Reports": await LoadMyReportsAsync(); break;
            case "AdminReports": await LoadAdminReportsAsync(); break;
        }
    }

    private async Task LoadBrowseAsync()
    {
        await RunAsync(async () =>
        {
            var studentId = CurrentUser?.Id;
            var tasks = await _api.BrowseAsync(SearchText, _lifetime.Token);
            if (CurrentUser?.Id != studentId) return;

            var selectedId = SelectedTask?.Id;
            Replace(BrowseTasks, tasks.Select(task => new BrowseTaskCard(task)
            {
                Application = MyApplications.FirstOrDefault(application => application.TaskId == task.Id),
            }));
            SelectedTask = FindSelection(BrowseTasks, selectedId, item => item.Id);
            if (selectedId is not null && SelectedTask is null && IsBrowsePage) BackToList();
            OnPropertyChanged(nameof(HasBrowseTasks));
            if (CanApply) await LoadApplicationsAsync();
        });
    }

    private async Task LoadMyTasksAsync()
    {
        await RunAsync(async () =>
        {
            var selectedId = SelectedOwnTask?.Id;
            Replace(MyTasks, await _api.GetMyTasksAsync(_lifetime.Token));
            SelectedOwnTask = FindSelection(MyTasks, selectedId, item => item.Id);
            if (selectedId is not null && SelectedOwnTask is null && IsMyTasksPage) BackToList();
        });
    }

    private async Task LoadApplicationsAsync()
    {
        if (!CanApply || CurrentUser is not { } student) return;
        var loadVersion = ++_applicationLoadVersion;
        await RunAsync(async () =>
        {
            var applications = await _api.GetMyApplicationsAsync(_lifetime.Token);
            if (CurrentUser?.Id != student.Id || loadVersion != _applicationLoadVersion) return;

            var selectedId = SelectedMyApplication?.Id;
            Replace(MyApplications, applications);
            SelectedMyApplication = FindSelection(MyApplications, selectedId, item => item.Id);
            if (selectedId is not null && SelectedMyApplication is null && IsApplicationsPage) BackToList();
            OnPropertyChanged(nameof(HasMyApplications));
            _hasLoadedApplications = true;
            foreach (var card in BrowseTasks)
                card.Application = applications.FirstOrDefault(application => application.TaskId == card.Id);
            OnPropertyChanged(nameof(CanApplyToSelectedTask));
        });
    }

    private void SaveApplicationLocally(TaskApplicationResponse application)
    {
        _applicationLoadVersion++;
        var existing = MyApplications.FirstOrDefault(item => item.Id == application.Id);
        if (existing is null) MyApplications.Insert(0, application);
        else MyApplications[MyApplications.IndexOf(existing)] = application;
        if (SelectedMyApplication?.Id == application.Id) SelectedMyApplication = application;
        OnPropertyChanged(nameof(HasMyApplications));

        var card = BrowseTasks.FirstOrDefault(item => item.Id == application.TaskId);
        if (card is not null) card.Application = application;
        OnPropertyChanged(nameof(CanApplyToSelectedTask));
    }

    private void ClearApplicationDraft()
    {
        ApplicationMessage = ProposedAmountText = ApplicationErrorMessage = string.Empty;
        CheckedVerificationBadge = CheckedRatingSummary = false;
    }

    private async Task LoadAgreementsAsync() => await RunAsync(async () =>
    {
        var selectedId = SelectedAgreement?.Id;
        Replace(MyAgreements, await _api.GetMyAgreementsAsync(_lifetime.Token));
        SelectedAgreement = FindSelection(MyAgreements, selectedId, item => item.Id);
        if (selectedId is not null && SelectedAgreement is null && IsAgreementsPage) BackToList();
    });

    private async Task LoadMyScheduleAsync() => await RunAsync(async () =>
    {
        Replace(ClassSchedule, await _api.GetMyScheduleAsync(_lifetime.Token));
        RefreshScheduleFit();
    });

    private async Task LoadAdminAsync() => await RunAsync(async () =>
    {
        var taskId = SelectedAdminTask?.Id;
        var userId = SelectedAdminUser?.Id;
        Replace(AdminTasks, await _api.GetAdminTasksAsync(_lifetime.Token));
        Replace(ReviewedAdminTasks, await _api.GetReviewedAdminTasksAsync(_lifetime.Token));
        Replace(AdminUsers, await _api.GetAdminUsersAsync(_lifetime.Token));
        var selectedTask = FindSelection(AdminTasks, taskId, item => item.Id)
            ?? FindSelection(ReviewedAdminTasks, taskId, item => item.Id);
        if (selectedTask is not null && SelectedAdminTask == selectedTask)
            await LoadAdminTaskDetailsAsync(selectedTask.Id);
        else
            SelectedAdminTask = selectedTask;
        SelectedAdminUser = FindSelection(AdminUsers, userId, item => item.Id);
        if (IsAdminPage && (taskId is not null || userId is not null)
            && SelectedAdminTask is null && SelectedAdminUser is null) BackToList();
    });

    private async Task LoadOwnTaskDetailsAsync(Guid taskId) => await RunAsync(async () =>
    {
        var detail = await _api.GetMyTaskAsync(taskId, _lifetime.Token);
        if (SelectedOwnTask?.Id != taskId) return;
        SelectedOwnTaskDetail = detail;
        UpdateMyTaskCard(detail.Task);
    });

    private void UpdateMyTaskCard(TaskSummaryResponse task)
    {
        var existing = MyTasks.FirstOrDefault(item => item.Id == task.Id);
        if (existing is not null) MyTasks[MyTasks.IndexOf(existing)] = task;
    }

    private async Task LoadAdminTaskDetailsAsync(Guid taskId) => await RunAsync(async () =>
    {
        var detail = await _api.GetAdminTaskAsync(taskId, _lifetime.Token);
        if (SelectedAdminTask?.Id == taskId && IsAdmin) SelectedAdminTaskDetail = detail;
    });

    private TaskWriteRequest BuildTaskWriteRequest()
    {
        if (TaskScheduleOption is < (int)ScheduleOption.Fixed or > (int)ScheduleOption.ToBeDiscussed)
            throw new InvalidOperationException("Choose a schedule.");
        var budget = HasFixedBudget ? ParseOptionalDecimal(TaskBudgetText, "budget") : null;
        var duration = ParseOptionalDecimal(TaskDurationText, "duration");
        var deadline = TaskDeadline is { } date ? DateOnly.FromDateTime(date) : (DateOnly?)null;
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
        TaskBudgetText = TaskPayTimingNote = TaskScheduleNote = string.Empty;
        TaskDeadline = null;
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
        TaskDeadline = detail.Task.Deadline?.ToDateTime(TimeOnly.MinValue);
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
        var selectedId = SelectedConversation?.Id;
        Replace(Conversations, await _api.GetConversationsAsync(_lifetime.Token));
        SelectedConversation = FindSelection(Conversations, selectedId, item => item.Id);
        if (selectedId is not null && SelectedConversation is null && IsMessagesPage) BackToList();
    });

    private async Task LoadNotificationsAsync() => await RunAsync(() => UpdateNotificationsAsync(_lifetime.Token));

    private async Task UpdateNotificationsAsync(CancellationToken cancellationToken)
    {
        if (CurrentUser is not { } user) return;
        var summary = await _api.GetNotificationSummaryAsync(cancellationToken);
        if (CurrentUser?.Id != user.Id || cancellationToken.IsCancellationRequested) return;
        UnreadNotificationCount = summary.UnreadCount;
        UnreadConversationCount = summary.UnreadConversationCount;
        Replace(NotificationItems, summary.Items);
    }

    private async Task LoadRatingsAsync() => await RunAsync(async () =>
    {
        var pendingId = SelectedPendingRating?.AgreementId;
        var ratingId = SelectedAdminRating?.Id;
        Replace(PendingRatings, CanRate ? await _api.GetPendingRatingsAsync(_lifetime.Token) : []);
        if (IsAdmin) Replace(AdminRatings, await _api.GetAdminRatingsAsync(_lifetime.Token));
        SelectedPendingRating = FindSelection(PendingRatings, pendingId, item => item.AgreementId);
        SelectedAdminRating = FindSelection(AdminRatings, ratingId, item => item.Id);
        if (IsRatingsPage && (pendingId is not null || ratingId is not null)
            && SelectedPendingRating is null && SelectedAdminRating is null) BackToList();
    });

    private async Task LoadAgreementRatingsAsync(Guid agreementId) => await RunAsync(async () =>
    {
        var ratings = await _api.GetRatingsForAgreementAsync(agreementId, _lifetime.Token);
        if (SelectedPendingRating?.AgreementId == agreementId) Replace(AgreementRatings, ratings);
    });

    private async Task LoadMyReportsAsync() => await RunAsync(async () =>
    {
        var selectedId = SelectedReport?.Id;
        Replace(MyReports, CanReport ? await _api.GetMyReportsAsync(_lifetime.Token) : []);
        SelectedReport = FindSelection(MyReports, selectedId, item => item.Id);
        if (selectedId is not null && SelectedReport is null && IsReportsPage) BackToList();
    });

    private async Task LoadAdminReportsAsync() => await RunAsync(async () =>
    {
        var selectedId = SelectedAdminReport?.Id;
        Replace(AdminReports, IsAdmin ? await _api.GetAdminReportsAsync(_lifetime.Token) : []);
        SelectedAdminReport = FindSelection(AdminReports, selectedId, item => item.Id);
        if (selectedId is not null && SelectedAdminReport is null && IsAdminReportsPage) BackToList();
    });

    private async Task LoadReportDetailsAsync(Guid reportId) => await RunAsync(async () =>
    {
        var details = await _api.GetReportAsync(reportId, _lifetime.Token);
        if (SelectedReport?.Id != reportId && SelectedAdminReport?.Id != reportId) return;
        ReportDetails = details;
        ReportStatementDraft = string.Empty;
    });

    private static IStorageProvider? GetStorageProvider() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;

    private void StartNotificationPolling()
    {
        StopNotificationPolling();
        if (!IsSignedIn) return;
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
                await UpdateNotificationsAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch { /* Poll errors are transient and notification bodies are never logged. */ }
            try { await Task.Delay(TimeSpan.FromSeconds(_pollSeconds), cancellationToken); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
        }
    }

    private async Task LoadConversationAsync(Guid id)
    {
        StopMessagePolling();
        var userId = CurrentUser?.Id;
        await RunAsync(async () =>
        {
            var result = await _api.GetConversationAsync(id, _lifetime.Token);
            if (!IsMessagesPage || CurrentUser?.Id != userId || SelectedConversation?.Id != id) return;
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
                if (cancellationToken.IsCancellationRequested || SelectedConversation?.Id != conversationId || !IsMessagesPage) return;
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
    {
        var details = await _api.GetAdminUserDetailsAsync(userId, _lifetime.Token);
        if (SelectedAdminUser?.Id == userId && IsAdmin) SelectedAdminUserDetails = details;
    });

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
        var userId = CurrentUser?.Id;
        await RunAsync(async () =>
        {
            var detail = await _api.GetTaskAsync(id, _lifetime.Token);
            if (CurrentUser?.Id != userId || SelectedTask?.Id != id) return;
            SelectedTaskDetail = detail;
            RefreshScheduleFit();
        });
    }

    private async Task RespondToApplicationAsync(bool accept)
    {
        if (SelectedOwnTask is not { } task || SelectedApplication is not { } application || CurrentUser is not { } poster) return;
        await RunAsync(async () =>
        {
            try
            {
                await _api.RespondToApplicationAsync(task.Id, application.Id, accept, _lifetime.Token);
            }
            catch (TaskMateApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Conflict
                && CurrentUser?.Id == poster.Id && SelectedOwnTask?.Id == task.Id)
            {
                await LoadOwnTaskDetailsAsync(task.Id);
                await LoadTaskApplicationsAsync();
                if (accept && SelectedOwnTask?.Id == task.Id && AcceptedTaskApplication?.Id == application.Id)
                {
                    await OpenAgreementForApplicationAsync(application.Id);
                    return;
                }
                throw;
            }
            if (CurrentUser?.Id != poster.Id) return;

            if (accept) UpdateMyTaskCard(task with { Status = "assigned" });
            if (SelectedOwnTask?.Id != task.Id) return;

            var updated = application with { Status = accept ? "accepted" : "declined" };
            var existing = TaskApplications.FirstOrDefault(item => item.Id == application.Id);
            var wasSelected = SelectedApplication?.Id == application.Id;
            if (existing is not null) TaskApplications[TaskApplications.IndexOf(existing)] = updated;
            if (wasSelected) SelectedApplication = updated;
            NotifyAcceptedTaskApplicationChanged();
            if (accept && SelectedOwnTaskDetail is { } detail)
                SelectedOwnTaskDetail = detail with { Task = detail.Task with { Status = "assigned" } };
            if (accept)
            {
                await OpenAgreementForApplicationAsync(application.Id);
                return;
            }
            await LoadOwnTaskDetailsAsync(task.Id);
            await LoadTaskApplicationsAsync();
            if (SelectedOwnTask?.Id == task.Id)
                StatusMessage = "Application declined.";
        });
    }

    private async Task UpdateAgreementAsync(Guid agreementId, Func<Task<System.Text.Json.JsonElement>> action)
    {
        await RunAsync(async () =>
        {
            await action();
            ReplaceAgreement(await _api.GetAgreementAsync(agreementId, _lifetime.Token));
        });
    }

    private async Task ReviewTaskAsync(string decision)
    {
        if (SelectedAdminTaskDetail is not { Task.Status: "pending_review" } detail) return;
        await RunAsync(async () =>
        {
            await _api.ReviewTaskAsync(detail.Task.Id,
                new TaskReviewRequest(decision, NullIfEmpty(ReviewNote), detail.SubmissionRevision), _lifetime.Token);
            BackToList();
            await LoadAdminAsync();
            StatusMessage = "Decision recorded. Open Reviewed tasks to see the history.";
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
        if (SelectedAgreement?.Id == updated.Id) SelectedAgreement = updated;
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

    private async Task RunAsync(Func<Task> action, Action<string>? setError = null)
    {
        setError ??= message => ErrorMessage = message;
        if (Interlocked.Increment(ref _busyCount) == 1) IsBusy = true;
        setError(string.Empty);
        try { await action(); }
        catch (TaskMateApiException exception) { setError(exception.Message); }
        catch (HttpRequestException) { setError("The TaskMate API could not be reached."); }
        catch (TaskCanceledException) { setError("The request timed out. Check the API connection and try again."); }
        catch (InvalidOperationException exception) { setError(exception.Message); }
        catch (FormatException exception) { setError(exception.Message); }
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

    private static DateOnly RequireDate(DateTime? value, string label) =>
        value is { } date ? DateOnly.FromDateTime(date) : throw new InvalidOperationException($"Choose the {label}.");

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

    private static T? FindSelection<T>(IEnumerable<T> items, Guid? id, Func<T, Guid> key) where T : class =>
        id is Guid selectedId ? items.FirstOrDefault(item => key(item) == selectedId) : null;

    partial void OnSelectedTaskChanged(BrowseTaskCard? oldValue, BrowseTaskCard? newValue)
    {
        OnPropertyChanged(nameof(CanApplyToSelectedTask));
        if (oldValue?.Id != newValue?.Id)
        {
            ClearApplicationDraft();
            SelectedTaskDetail = null;
        }
        if (newValue is not null && IsSignedIn) _ = LoadTaskDetailAsync(newValue.Id);
    }

    partial void OnSelectedOwnTaskChanged(TaskSummaryResponse? value)
    {
        TaskApplications.Clear();
        NotifyAcceptedTaskApplicationChanged();
        SelectedOwnTaskDetail = null;
        OnPropertyChanged(nameof(CanEditSelectedTask));
        OnPropertyChanged(nameof(CanDeclineApplication));
        OnPropertyChanged(nameof(CanAcceptApplication));
        if (value is not null && IsSignedIn)
        {
            _ = LoadTaskApplicationsAsync();
            _ = LoadOwnTaskDetailsAsync(value.Id);
        }
    }

    private void NotifyAcceptedTaskApplicationChanged()
    {
        OnPropertyChanged(nameof(AcceptedTaskApplication));
        OnPropertyChanged(nameof(CanOpenApplicantAgreement));
    }

    partial void OnSelectedAgreementChanged(AgreementResponse? oldValue, AgreementResponse? newValue)
    {
        NotifyAgreementWorkflowChanged();
        if (oldValue?.Id == newValue?.Id)
        {
            if (!CanProposeAgreement) IsAgreementTermsEditorOpen = false;
            return;
        }
        IsAgreementTermsEditorOpen = false;
        agreementTermsBaseVersion = null;
        VersionFinalAmount = VersionDeliverables = VersionTerms = VersionPaymentArrangement = string.Empty;
        VersionDueDate = null;
        AgreementCancellationReason = string.Empty;
        PaymentAmount = PaymentNote = string.Empty;
        PaymentDate = null;
    }

    private void NotifyAgreementWorkflowChanged()
    {
        OnPropertyChanged(nameof(IsAgreementNegotiating));
        OnPropertyChanged(nameof(IsAgreementLocked));
        OnPropertyChanged(nameof(CurrentAgreementVersion));
        OnPropertyChanged(nameof(PreviousAgreementVersions));
        OnPropertyChanged(nameof(HasPreviousAgreementVersions));
        OnPropertyChanged(nameof(CanProposeAgreement));
        OnPropertyChanged(nameof(CanConfirmAgreement));
        OnPropertyChanged(nameof(NeedsInitialAgreementTerms));
        OnPropertyChanged(nameof(CanMarkDelivered));
        OnPropertyChanged(nameof(CanRecordCompletion));
        OnPropertyChanged(nameof(CanRecordPayment));
        OnPropertyChanged(nameof(CanRespondToPayment));
        OnPropertyChanged(nameof(AgreementNextStep));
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

    partial void OnSelectedConversationChanged(ConversationSummaryResponse? oldValue, ConversationSummaryResponse? newValue)
    {
        if (oldValue?.Id == newValue?.Id) return;
        ConversationMessages.Clear();
        if (newValue is not null && IsSignedIn && IsMessagesPage) _ = LoadConversationAsync(newValue.Id);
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
        NotifyAgreementWorkflowChanged();
        OnPropertyChanged(nameof(CanApplyToSelectedTask));
        OnPropertyChanged(nameof(CurrentUserInitials));
        OnPropertyChanged(nameof(IsStudentAccount));
        OnPropertyChanged(nameof(IsFacultyAccount));
        OnPropertyChanged(nameof(IsOrganizationAccount));
        OnPropertyChanged(nameof(IsPosterVerificationPending));
        OnPropertyChanged(nameof(CanMessage));
        OnPropertyChanged(nameof(CanRate));
        OnPropertyChanged(nameof(CanReviewRatings));
        OnPropertyChanged(nameof(CanReport));
        OnPropertyChanged(nameof(CanEditSelectedTask));
        OnPropertyChanged(nameof(CanAcceptApplication));
        OnPropertyChanged(nameof(CanDeclineApplication));
        OnPropertyChanged(nameof(CanOpenApplicantAgreement));
    }

    partial void OnActivePageChanged(string value) => OnPropertyChanged(nameof(IsBrowsePage));
    partial void OnAuthModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsSignInMode));
        OnPropertyChanged(nameof(IsRegisterMode));
        OnPropertyChanged(nameof(IsVerifyMode));
    }
    partial void OnSelectedCategoryOptionChanged(TaskMateOption? value) => TaskCategory = value?.Key ?? string.Empty;
    partial void OnSelectedWorkTypeOptionChanged(TaskMateOption? value) => TaskWorkType = value?.Key ?? string.Empty;
    partial void OnSelectedWorkModeOptionChanged(TaskMateOption? value) => TaskWorkMode = value?.Key ?? string.Empty;
    partial void OnSelectedPayTimingOptionChanged(TaskMateOption? value) => TaskPayTiming = value?.Key ?? string.Empty;
    partial void OnSelectedScheduleDayOptionChanged(TaskMateOption? value) { if (value is not null) ScheduleDay = value.Key; }
    partial void OnSelectedPaymentMethodOptionChanged(TaskMateOption? value) { if (value is not null) PaymentMethod = value.Key; }
    partial void OnSelectedReportTypeOptionChanged(TaskMateOption? value) { }
    partial void OnEditingTaskIdChanged(Guid? value) => OnPropertyChanged(nameof(TaskSubmitButtonText));
}
