# Run with pwsh against a migrated, isolated API with seeded demo accounts.
param (
    [Parameter(Mandatory)]
    [uri]$ApiUrl
)

$ErrorActionPreference = 'Stop'
if (!$ApiUrl.IsLoopback -or $ApiUrl.Port -eq 5180) {
    throw 'Use an isolated test API on a separate loopback port.'
}
if ([string]::IsNullOrWhiteSpace($env:TASKMATE_DEMO_PASSWORD)) {
    throw 'Set TASKMATE_DEMO_PASSWORD before running the check.'
}
$base = $ApiUrl.GetLeftPart([UriPartial]::Authority)

function Invoke-Api([string]$Path, [string]$Method, [hashtable]$Headers, $Payload) {
    $request = @{
        Uri = "$base/api/v1/$Path"
        Method = $Method
        Headers = $Headers
        SkipHttpErrorCheck = $true
        StatusCodeVariable = 'statusCode'
    }
    if ($null -ne $Payload) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json $Payload -Depth 5
    }
    $result = Invoke-RestMethod @request
    if ($statusCode -ge 400) { throw "$Method $Path returned HTTP $statusCode." }
    $result
}

function New-Session([string]$Role) {
    $login = Invoke-Api 'auth/login' Post @{} @{
        email = "$Role.demo@example.test"
        password = $env:TASKMATE_DEMO_PASSWORD
    }
    @{ Authorization = "Bearer $($login.accessToken)" }
}

function New-TestAgreement([hashtable]$Details, $ProposedAmount) {
    $taskData = @{
        title = 'Synthetic agreement draft check'
        description = 'Caption a sample clip.'
        category = 'writing_and_editing'
        workType = 'one_time_gig'
        complexity = 'medium'
        workMode = 'remote'
        scheduleFlexible = $true
        scheduleDays = @()
    }
    foreach ($field in $Details.Keys) { $taskData[$field] = $Details[$field] }
    $task = Invoke-Api 'tasks' Post $faculty $taskData
    Invoke-Api "admin/tasks/$($task.id)/decision" Post $admin @{ decision = 'approve' } | Out-Null
    $application = Invoke-Api "browse/tasks/$($task.id)/applications" Post $student @{
        message = 'Synthetic application.'
        proposedAmount = $ProposedAmount
        checkedVerificationBadge = $true
        checkedRatingSummary = $true
    }
    Invoke-Api "tasks/$($task.id)/applications/$($application.id)/accept" Post $faculty
}

try {
    $faculty = New-Session 'faculty'
    $student = New-Session 'student'
    $admin = New-Session 'admin'
    $deadline = [DateOnly]::FromDateTime([DateTime]::Today.AddDays(7)).ToString('yyyy-MM-dd', [cultureinfo]::InvariantCulture)
    $agreement = New-TestAgreement @{
        budget = 525.50
        deadline = $deadline
        deliverables = 'A captioned clip.'
        payTiming = 'upon_completion'
        payTimingNote = 'After review.'
    } 600
    $path = "agreements/$($agreement.id)"
    $facultyDraft = (Invoke-Api $path Get $faculty).initialDraft
    $studentDraft = (Invoke-Api $path Get $student).initialDraft
    if ($facultyDraft.finalAmount -ne 525.50 -or $facultyDraft.dueDate -ne $deadline -or
        $facultyDraft.deliverables -ne 'A captioned clip.' -or $facultyDraft.terms -or
        $facultyDraft.paymentArrangement -notmatch 'Upon completion\s+After review\.' -or
        (ConvertTo-Json $facultyDraft -Compress) -ne (ConvertTo-Json $studentDraft -Compress)) {
        throw 'Participants should see the same draft based on the fixed terms of the posting.'
    }

    $saved = Invoke-Api "$path/versions" Post $faculty @{
        finalAmount = $facultyDraft.finalAmount
        dueDate = $facultyDraft.dueDate
        deliverables = $facultyDraft.deliverables
        paymentArrangement = $facultyDraft.paymentArrangement
    }
    $version = $saved.versions | Where-Object id -eq $saved.currentVersionId
    if (!$version -or $version.terms -ne '' -or (Invoke-Api $path Get $student).initialDraft) {
        throw 'Saving without additional terms should create a version that supersedes the draft.'
    }
    $confirmed = Invoke-Api "$path/versions/$($version.id)/confirm" Post $student @{}
    if ($confirmed.status -ne 'agreed') { throw 'The student could not confirm the proposal.' }

    $agreement = New-TestAgreement @{
        budgetToBeDiscussed = $true
        payTiming = 'to_be_discussed'
        requiredActivities = 'Proofread the captions.'
    } 410
    $draft = (Invoke-Api "agreements/$($agreement.id)" Get $student).initialDraft
    if ($draft.finalAmount -ne 410 -or $draft.deliverables -ne 'Caption a sample clip.' -or
        $draft.terms -ne 'Proofread the captions.' -or $draft.dueDate -or $draft.paymentArrangement) {
        throw 'The open-budget draft should use the applicant estimate, preserve work notes, and leave missing details blank.'
    }
    Write-Output 'Passed: shared prefills, optional terms, confirmation, and undecided posting details.'
}
finally {
    foreach ($session in @($faculty, $student, $admin)) {
        if ($session) { Invoke-Api 'auth/logout' Post $session | Out-Null }
    }
}
