using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskMate.Contracts;
using TaskMate.Domain.Access;

namespace TaskMate.Desktop.ViewModels;

public sealed record RegistrationRole(AccountType Type, string Label, string Badge, string Description);
public sealed record RegistrationPasswordCheck(string Label, bool IsMet)
{
    public string Marker => IsMet ? "✓" : "○";
}

public partial class MainViewModel
{
    private static readonly TaskMateOption OtherAffiliation = new("__other__", "Other (specify below)");
    private static readonly EmailAddressAttribute RegistrationEmailValidator = new();
    private const int MinimumPasswordLength = 12;

    private bool registrationConfigured;
    private bool requireInstitutionalRegistrationEmail;
    private bool autoVerifyRegistrationStudent = true;
    private bool allowUnverifiedBrowse = true;
    private string[] institutionalEmailDomains = ["cmu.edu.ph"];
    private TaskMateOption[] studentPrograms = [OtherAffiliation];
    private TaskMateOption[] facultyDepartments = [OtherAffiliation];

    [ObservableProperty] private IReadOnlyList<RegistrationRole> registrationRoles = CreateRegistrationRoles();
    [ObservableProperty] private RegistrationRole? selectedRegistrationRole;
    [ObservableProperty] private int registrationStep = 1;
    [ObservableProperty] private string registrationFirstName = string.Empty;
    [ObservableProperty] private string registrationMiddleInitial = string.Empty;
    [ObservableProperty] private string registrationLastName = string.Empty;
    [ObservableProperty] private string registrationEmail = string.Empty;
    [ObservableProperty] private string registrationPassword = string.Empty;
    [ObservableProperty] private string registrationPasswordConfirmation = string.Empty;
    [ObservableProperty] private bool revealRegistrationPassword;
    [ObservableProperty] private bool revealRegistrationConfirmation;
    [ObservableProperty] private string registrationIdNumber = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsOtherRegistrationAffiliation))]
    private TaskMateOption? selectedRegistrationAffiliation;
    [ObservableProperty] private string customRegistrationAffiliation = string.Empty;
    [ObservableProperty] private string registrationOrganization = string.Empty;
    [ObservableProperty] private string registrationPosition = string.Empty;
    [ObservableProperty] private string registrationSupportingInfo = string.Empty;

    private AccountType RegistrationAccountType => SelectedRegistrationRole?.Type ?? AccountType.Student;
    public bool IsStudentRegistration => RegistrationAccountType == AccountType.Student;
    public bool IsOrganizationRegistration => RegistrationAccountType == AccountType.Organization;
    public bool IsOtherRegistrationAffiliation => SelectedRegistrationAffiliation?.Key == OtherAffiliation.Key;
    public IReadOnlyList<TaskMateOption> RegistrationAffiliations => IsStudentRegistration ? studentPrograms : facultyDepartments;
    public string RegistrationAffiliationLabel => IsStudentRegistration ? "College and program" : "College or office";
    public string RegistrationAffiliationHint => $"Select {RegistrationAffiliationLabel.ToLowerInvariant()}";
    public string RegistrationIdLabel => IsStudentRegistration ? "Student ID number" : "Employee ID number";
    public bool IsRegistrationRoleStep => RegistrationStep == 1;
    public bool IsRegistrationBasicsStep => RegistrationStep == 2;
    public bool IsRegistrationDetailsStep => RegistrationStep == 3;
    public bool RegistrationCanGoBack => RegistrationStep > 1;

    private bool IsInstitutionalRegistrationEmail
    {
        get
        {
            var email = RegistrationEmail.Trim();
            var separator = email.LastIndexOf('@');
            return separator >= 0 && institutionalEmailDomains.Contains(email[(separator + 1)..], StringComparer.OrdinalIgnoreCase);
        }
    }

    private bool RegistrationNeedsDetails =>
        !IsStudentRegistration || requireInstitutionalRegistrationEmail || IsInstitutionalRegistrationEmail;
    public bool ShowCampusEmailNotice => IsStudentRegistration && IsInstitutionalRegistrationEmail;
    public string RegistrationProgressText => $"Step {RegistrationStep} of {(RegistrationNeedsDetails ? 3 : 2)}";
    public double RegistrationProgress => 100d * RegistrationStep / (RegistrationNeedsDetails ? 3 : 2);
    public string RegistrationStageLabel => RegistrationStep switch
    {
        1 => "Choose your role",
        2 => "Account basics",
        _ when IsStudentRegistration => "CMU student details",
        _ when IsOrganizationRegistration => "Organization details",
        _ => "Faculty / staff details",
    };
    public string RegistrationActionLabel => RegistrationStep switch
    {
        1 => $"Continue as {SelectedRegistrationRole?.Label ?? "CMU Student"}",
        2 when RegistrationNeedsDetails => IsOrganizationRegistration ? "Continue to organization details" : "Continue to campus details",
        _ => "Create account & send code",
    };

    public string RegistrationEmailHint
    {
        get
        {
            if (ShowCampusEmailNotice)
                return autoVerifyRegistrationStudent
                    ? "CMU institutional email detected. Add your Student ID and program next. Confirming the email code will verify your CMU student account."
                    : "CMU institutional email detected. Add your Student ID and program next for administrator review.";
            if (!IsOrganizationRegistration && requireInstitutionalRegistrationEmail)
                return "Use your CMU institutional email address.";
            return IsStudentRegistration
                ? "Use your personal or CMU email. We’ll send a 6-digit code."
                : "Use an email you can access to receive your 6-digit code.";
        }
    }

    public string RegistrationVerificationHint => IsStudentRegistration
        ? StudentVerificationHint()
        : "After email confirmation, an administrator reviews your account details before you can post tasks.";

    private string StudentVerificationHint()
    {
        var campus = autoVerifyRegistrationStudent
            ? "CMU students can verify their campus status by confirming a CMU email and providing their Student ID and program."
            : "An administrator reviews your CMU student details.";
        return !requireInstitutionalRegistrationEmail && allowUnverifiedBrowse
            ? $"{campus} Personal email accounts can browse approved tasks while awaiting verification."
            : campus;
    }

    public IReadOnlyList<RegistrationPasswordCheck> RegistrationPasswordChecks =>
    [
        new($"At least {MinimumPasswordLength} characters", RegistrationPassword.Length >= MinimumPasswordLength),
        new("At least one uppercase letter (A–Z)", RegistrationPassword.Any(char.IsAsciiLetterUpper)),
        new("At least one lowercase letter (a–z)", RegistrationPassword.Any(char.IsAsciiLetterLower)),
        new("At least one number (0–9)", RegistrationPassword.Any(char.IsAsciiDigit)),
        new("At least one symbol (e.g. ! @ # $ %)", RegistrationPassword.Any(value => !char.IsAsciiLetterOrDigit(value))),
        new("Passwords match", RegistrationPassword.Length > 0 && RegistrationPassword == RegistrationPasswordConfirmation),
    ];
    public bool RegistrationPasswordReady => RegistrationPasswordChecks.All(check => check.IsMet);

    [RelayCommand]
    private async Task ShowRegistrationAsync()
    {
        AuthMode = "Register";
        RegistrationStep = 1;
        SelectedRegistrationRole ??= RegistrationRoles[0];
        ClearMessages();
        if (!registrationConfigured)
            await RunAsync(async () => ApplyRegistrationConfiguration(await _api.GetConfigurationAsync(_lifetime.Token)));
    }

    [RelayCommand]
    private void GoBackInRegistration()
    {
        if (RegistrationStep > 1) RegistrationStep--;
        ClearMessages();
    }

    [RelayCommand]
    private async Task ContinueRegistrationAsync()
    {
        if (!IsRegisterMode) return;
        ClearMessages();
        if (IsRegistrationRoleStep)
        {
            SelectedRegistrationRole ??= RegistrationRoles[0];
            RegistrationStep = 2;
            return;
        }

        await RunAsync(async () =>
        {
            var fullName = ValidateRegistrationBasics();
            if (IsRegistrationBasicsStep && RegistrationNeedsDetails)
            {
                RegistrationStep = 3;
                return;
            }

            var email = RegistrationEmail.Trim();
            var request = BuildRegistrationRequest(fullName, email);
            var result = await _api.RegisterAsync(request, _lifetime.Token);
            ResetRegistrationPasswords();
            ClearRegistrationDetails();
            RegistrationFirstName = RegistrationMiddleInitial = RegistrationLastName = string.Empty;
            VerificationEmail = email;
            VerificationCode = string.Empty;
            AuthMode = "Verify";
            StatusMessage = result.Message;
        });
    }

    private string ValidateRegistrationBasics()
    {
        var first = CleanNamePart(RegistrationFirstName);
        var last = CleanNamePart(RegistrationLastName);
        var middle = Regex.Replace(RegistrationMiddleInitial, @"[\s.]+", "");
        if (!Regex.IsMatch(first, @"^[\p{L}\p{M} '.-]+$") || !Regex.IsMatch(first, @"\p{L}"))
            throw new InvalidOperationException("Enter a valid first name.");
        if (!Regex.IsMatch(last, @"^[\p{L}\p{M} '.-]+$") || !Regex.IsMatch(last, @"\p{L}"))
            throw new InvalidOperationException("Enter a valid last name.");
        if (middle.Length > 0 && !Regex.IsMatch(middle, @"^\p{L}+$"))
            throw new InvalidOperationException("Use letters only for your middle initial.");
        var name = middle.Length > 0 ? $"{first} {middle.ToUpperInvariant()}. {last}" : $"{first} {last}";
        if (name.Length > 160) throw new InvalidOperationException("Enter a full name with no more than 160 characters.");
        if (!RegistrationEmailValidator.IsValid(RegistrationEmail.Trim()))
            throw new InvalidOperationException("Enter a valid email address to receive your verification code.");
        if (!IsOrganizationRegistration && requireInstitutionalRegistrationEmail && !IsInstitutionalRegistrationEmail)
            throw new InvalidOperationException("Use your CMU institutional email address.");
        if (!RegistrationPasswordReady)
            throw new InvalidOperationException("Complete the password checklist before continuing.");
        return name;
    }

    private RegisterRequest BuildRegistrationRequest(string name, string email)
    {
        if (!RegistrationNeedsDetails)
            return new RegisterRequest(name, email, RegistrationPassword, RegistrationPasswordConfirmation, RegistrationAccountType);

        if (IsOrganizationRegistration)
        {
            if (RegistrationOrganization.Trim().Length < 2 || RegistrationPosition.Trim().Length < 2
                || string.IsNullOrWhiteSpace(RegistrationSupportingInfo))
                throw new InvalidOperationException("Enter your organization name, position, and supporting description.");
            return new RegisterRequest(name, email, RegistrationPassword, RegistrationPasswordConfirmation, RegistrationAccountType,
                OrganizationName: RegistrationOrganization.Trim(), Position: RegistrationPosition.Trim(),
                SupportingInfo: RegistrationSupportingInfo.Trim());
        }

        var affiliation = IsOtherRegistrationAffiliation
            ? NullIfEmpty(CustomRegistrationAffiliation) : SelectedRegistrationAffiliation?.Label;
        if (RegistrationIdNumber.Trim().Length < 2 || affiliation is null || affiliation.Length < 2)
            throw new InvalidOperationException($"Enter your {RegistrationIdLabel.ToLowerInvariant()} and {RegistrationAffiliationLabel.ToLowerInvariant()}.");
        return new RegisterRequest(name, email, RegistrationPassword, RegistrationPasswordConfirmation, RegistrationAccountType,
            RegistrationIdNumber.Trim(), affiliation);
    }

    private void ResetRegistrationPasswords()
    {
        RegistrationPassword = RegistrationPasswordConfirmation = string.Empty;
        RevealRegistrationPassword = RevealRegistrationConfirmation = false;
    }

    private void ClearRegistrationDetails()
    {
        RegistrationIdNumber = CustomRegistrationAffiliation = string.Empty;
        SelectedRegistrationAffiliation = null;
        RegistrationOrganization = RegistrationPosition = RegistrationSupportingInfo = string.Empty;
    }

    private void ApplyRegistrationConfiguration(TaskMateConfigurationResponse configuration)
    {
        var role = RegistrationAccountType;
        requireInstitutionalRegistrationEmail = configuration.RequireInstitutionalEmail;
        autoVerifyRegistrationStudent = configuration.AutoVerifyInstitutionalEmail;
        allowUnverifiedBrowse = configuration.UnverifiedStudentsCanBrowse;
        institutionalEmailDomains = configuration.InstitutionalEmailDomains.Select(domain => domain.Trim()).ToArray();
        studentPrograms = configuration.StudentPrograms.Where(option => option.Key != OtherAffiliation.Key).Append(OtherAffiliation).ToArray();
        facultyDepartments = configuration.FacultyDepartments.Where(option => option.Key != OtherAffiliation.Key).Append(OtherAffiliation).ToArray();
        RegistrationRoles = CreateRegistrationRoles().Select(item =>
        {
            var label = configuration.UserTypes.FirstOrDefault(option => string.Equals(option.Key, item.Type.ToString(), StringComparison.OrdinalIgnoreCase))?.Label;
            return label is null ? item : item with { Label = label };
        }).ToArray();
        SelectedRegistrationRole = RegistrationRoles.Single(item => item.Type == role);
        OnPropertyChanged(nameof(RegistrationAffiliations));
        NotifyRegistrationProgress();
        registrationConfigured = true;
    }

    private static RegistrationRole[] CreateRegistrationRoles() =>
    [
        new(AccountType.Student, "CMU Student", "Browse & apply", "Find campus tasks and apply once your student account is verified."),
        new(AccountType.FacultyStaff, "CMU Faculty / Staff", "Post tasks", "Post tasks for verified CMU students after administrator approval. Faculty and staff cannot apply."),
        new(AccountType.Organization, "Office or Organization Representative", "Post tasks", "For campus offices and approved employers. Organization accounts cannot browse or apply."),
    ];

    private static string CleanNamePart(string value) => Regex.Replace(value.Trim(), @"\s+", " ");

    partial void OnRegistrationStepChanged(int value)
    {
        OnPropertyChanged(nameof(IsRegistrationRoleStep));
        OnPropertyChanged(nameof(IsRegistrationBasicsStep));
        OnPropertyChanged(nameof(IsRegistrationDetailsStep));
        OnPropertyChanged(nameof(RegistrationCanGoBack));
        NotifyRegistrationProgress();
    }

    partial void OnSelectedRegistrationRoleChanged(RegistrationRole? oldValue, RegistrationRole? newValue)
    {
        if (oldValue?.Type != newValue?.Type) ClearRegistrationDetails();
        OnPropertyChanged(nameof(IsStudentRegistration));
        OnPropertyChanged(nameof(IsOrganizationRegistration));
        OnPropertyChanged(nameof(RegistrationAffiliations));
        OnPropertyChanged(nameof(RegistrationAffiliationLabel));
        OnPropertyChanged(nameof(RegistrationAffiliationHint));
        OnPropertyChanged(nameof(RegistrationIdLabel));
        NotifyRegistrationProgress();
    }

    partial void OnRegistrationEmailChanged(string value) => NotifyRegistrationProgress();
    partial void OnRegistrationPasswordChanged(string value) => NotifyRegistrationPasswordChecks();
    partial void OnRegistrationPasswordConfirmationChanged(string value) => NotifyRegistrationPasswordChecks();

    private void NotifyRegistrationProgress()
    {
        OnPropertyChanged(nameof(RegistrationProgressText));
        OnPropertyChanged(nameof(RegistrationProgress));
        OnPropertyChanged(nameof(RegistrationStageLabel));
        OnPropertyChanged(nameof(RegistrationActionLabel));
        OnPropertyChanged(nameof(RegistrationEmailHint));
        OnPropertyChanged(nameof(ShowCampusEmailNotice));
        OnPropertyChanged(nameof(RegistrationVerificationHint));
    }

    private void NotifyRegistrationPasswordChecks()
    {
        OnPropertyChanged(nameof(RegistrationPasswordChecks));
        OnPropertyChanged(nameof(RegistrationPasswordReady));
    }
}
