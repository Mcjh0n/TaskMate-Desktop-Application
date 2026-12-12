using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TaskMate.Contracts;
using TaskMate.Desktop;
using TaskMate.Desktop.Services;
using TaskMate.Desktop.ViewModels;
using TaskMate.Domain.Access;

internal static class Program
{
    // Run against an isolated loopback API with an empty database, campus.example.test
    // as its institutional domain, and SMTP at 127.0.0.1:2527 with TLS disabled.
    private const string Password = "TaskMateFixture42!";
    private static readonly string RunId = Guid.NewGuid().ToString("N")[..8];

    [STAThread]
    public static int Main(string[] args)
    {
        if (!Uri.TryCreate(Environment.GetEnvironmentVariable("TASKMATE_API_URL"), UriKind.Absolute, out var api)
            || !api.IsLoopback || api.Port == 5180)
            throw new InvalidOperationException("Use an isolated test API on a separate loopback port.");
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont()
            .AfterSetup(_ => Dispatcher.UIThread.Post(RunAsync)).StartWithClassicDesktopLifetime(args);
    }

    private static async void RunAsync()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime
            || lifetime.MainWindow is not { } window) throw new InvalidOperationException("The desktop window did not open.");
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        window.Title = "TaskMate registration check";
        try
        {
            await using var inbox = new TestInbox();
            var configuration = await new TaskMateApiClient().GetConfigurationAsync();
            Check(configuration.InstitutionalEmailDomains.Contains("campus.example.test") && !configuration.RequireInstitutionalEmail
                && configuration.AutoVerifyInstitutionalEmail, "Use the isolated registration configuration.");

            var student = await BeginAsync(window, AccountType.Student, "campus.example.test");
            Check(student.RegistrationProgressText == "Step 2 of 3" && student.ShowCampusEmailNotice,
                "A campus student needs the campus-details step.");
            await student.ContinueRegistrationCommand.ExecuteAsync(null);
            Check(student.IsRegistrationDetailsStep && student.RegistrationAffiliations.Count == 14
                && student.RegistrationAffiliations[0].Label.EndsWith("BSIT")
                && student.RegistrationAffiliations[2].Label.EndsWith("BSIS"),
                "The college and program menu does not match the web order.");
            await student.ContinueRegistrationCommand.ExecuteAsync(null);
            Check(student.IsRegistrationDetailsStep && student.ErrorMessage.Length > 0, "Required campus fields were skipped.");
            student.RegistrationIdNumber = "TEST-110";
            student.SelectedRegistrationAffiliation = student.RegistrationAffiliations[0];
            var campus = await CompleteAsync(student, inbox);
            Check(campus.User is { Name: "Test Student A. Rivera Jr.", VerificationStatus: "Verified", CanApply: true }
                && campus.PrivateDetails is { IdNumber: "TEST-110", InstitutionalEmailVerifiedAt: not null }
                && campus.PrivateDetails.Affiliation?.EndsWith("BSIT") == true,
                "The saved campus student details or automatic verification did not match.");

            var personal = await BeginAsync(window, AccountType.Student, "personal.example.test");
            Check(personal.RegistrationProgressText == "Step 2 of 2" && personal.RegistrationActionLabel == "Create account & send code",
                "Personal-email students must be able to skip campus details.");
            var preview = await CompleteAsync(personal, inbox);
            Check(preview.User is { VerificationStatus: "Unverified", CanBrowse: true, CanApply: false }
                && preview.PrivateDetails is { IdNumber: null, Affiliation: null }, "Personal students should have read-only browse access.");

            var faculty = await BeginAsync(window, AccountType.FacultyStaff, "campus.example.test");
            await faculty.ContinueRegistrationCommand.ExecuteAsync(null);
            faculty.RegistrationIdNumber = "TEST-EMP-2";
            faculty.SelectedRegistrationAffiliation = faculty.RegistrationAffiliations.Last();
            Check(faculty.IsOtherRegistrationAffiliation, "Other did not enable the custom campus office field.");
            faculty.CustomRegistrationAffiliation = "Fixture campus office";
            var employee = await CompleteAsync(faculty, inbox);
            Check(employee.User is { VerificationStatus: "Pending", CanPost: false }
                && employee.PrivateDetails is { EmployeeId: "TEST-EMP-2", DepartmentUnit: "Fixture campus office" },
                "Faculty details must be saved for administrator review.");

            var organization = await BeginAsync(window, AccountType.Organization, "personal.example.test");
            await organization.ContinueRegistrationCommand.ExecuteAsync(null);
            organization.RegistrationOrganization = "Fixture organization";
            organization.RegistrationPosition = "Representative";
            organization.RegistrationSupportingInfo = "Synthetic account for registration testing.";
            var representative = await CompleteAsync(organization, inbox);
            Check(representative.User is { VerificationStatus: "Pending", CanPost: false }
                && representative.PrivateDetails is { OrganizationName: "Fixture organization", Position: "Representative",
                    SupportingInfo: "Synthetic account for registration testing." }, "Organization details must be saved for administrator review.");
            Console.WriteLine("Passed all four registration paths, email delivery, code confirmation, and saved account details.");
            lifetime.Shutdown();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception.Message);
            lifetime.Shutdown(1);
        }
    }

    private static async Task<MainViewModel> BeginAsync(Window window, AccountType type, string domain)
    {
        var model = new MainViewModel();
        window.DataContext = model;
        await model.ShowRegistrationCommand.ExecuteAsync(null);
        var list = window.GetVisualDescendants().OfType<ListBox>().Single(control => control.Classes.Contains("registration-roles"));
        Check(list.IsEffectivelyVisible && model.RegistrationRoles.Count == 3, "The three role cards did not render.");
        list.SetCurrentValue(ListBox.SelectedItemProperty, model.RegistrationRoles.Single(role => role.Type == type));
        Check(model.SelectedRegistrationRole?.Type == type, "The role selection did not bind.");
        await model.ContinueRegistrationCommand.ExecuteAsync(null);
        Check(model.IsRegistrationBasicsStep, "Continue did not open the account basics.");
        await model.ContinueRegistrationCommand.ExecuteAsync(null);
        Check(model.IsRegistrationBasicsStep && model.ErrorMessage.Length > 0, "Blank account basics were accepted.");
        model.RegistrationFirstName = "  Test    Student ";
        model.RegistrationMiddleInitial = "a.";
        model.RegistrationLastName = "Rivera Jr.";
        model.RegistrationEmail = $"{type}-{RunId}@{domain}".ToLowerInvariant();
        model.RegistrationPassword = Password;
        model.RegistrationPasswordConfirmation = Password;
        Check(model.RegistrationPasswordReady, "The password checklist did not react to the inputs.");
        return model;
    }

    private static async Task<(CurrentUserResponse User, PrivateAccountDetailsResponse PrivateDetails)> CompleteAsync(
        MainViewModel model, TestInbox inbox)
    {
        await model.ContinueRegistrationCommand.ExecuteAsync(null);
        Check(model.IsVerifyMode && model.RegistrationPassword.Length == 0, $"Registration did not reach email verification. {model.ErrorMessage}");
        model.VerificationCode = inbox.TakeCode(model.VerificationEmail);
        await model.VerifyEmailCommand.ExecuteAsync(null);
        Check(model.IsSignInMode, "Email confirmation did not return to sign-in.");
        var api = new TaskMateApiClient();
        var session = await api.LoginAsync(new LoginRequest(model.LoginEmail, Password));
        api.SetAccessToken(session.AccessToken);
        return (session.User, await api.GetPrivateDetailsAsync());
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
