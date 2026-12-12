# Run against a migrated, isolated development database with seeded demo accounts.
# Set TASKMATE_DEMO_PASSWORD and pass the test API's loopback URL (such as port 5189).
param (
    [Parameter(Mandatory)]
    [uri]$ApiUrl
)

$ErrorActionPreference = 'Stop'
if (-not $ApiUrl.IsLoopback -or $ApiUrl.Port -eq 5180) {
    throw 'Use a separate local test API, away from the normal app on port 5180.'
}
if ([string]::IsNullOrWhiteSpace($env:TASKMATE_DEMO_PASSWORD)) {
    throw 'Set TASKMATE_DEMO_PASSWORD before running the check.'
}
$base = $ApiUrl.GetLeftPart([UriPartial]::Authority)

function Invoke-TaskMate([string]$Path, [string]$Method, [hashtable]$Headers, $Payload) {
    $request = @{ Uri = "$base/api/v1/$Path"; Method = $Method; Headers = $Headers; SkipHttpErrorCheck = $true; StatusCodeVariable = 'httpStatus' }
    if ($null -ne $Payload) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json -InputObject $Payload -Depth 6
    }
    $result = Invoke-RestMethod @request
    if ($httpStatus -ge 400) { throw "$Method $Path returned HTTP $httpStatus." }
    $result
}

function New-DemoSession([string]$Email) {
    $session = Invoke-TaskMate 'auth/login' Post @{} @{ email = $Email; password = $env:TASKMATE_DEMO_PASSWORD }
    @{ Authorization = "Bearer $($session.accessToken)" }
}

$sessions = @()
try {
    $faculty = New-DemoSession 'faculty.demo@example.test'
    $sessions += $faculty
    $student = New-DemoSession 'student.demo@example.test'
    $sessions += $student
    $admin = New-DemoSession 'admin.demo@example.test'
    $sessions += $admin

    $task = Invoke-TaskMate 'tasks' Post $faculty @{
        title = 'Workflow Test: Private messages'
        description = 'Synthetic test task for checking message history and updates.'
        category = 'writing_and_editing'
        workType = 'one_time_gig'
        complexity = 'medium'
        workMode = 'remote'
        budget = 500
        payTiming = 'upon_completion'
        scheduleDays = @()
        scheduleFlexible = $true
    }
    Invoke-TaskMate "admin/tasks/$($task.id)/decision" Post $admin @{ decision = 'approve' } | Out-Null
    $application = Invoke-TaskMate "browse/tasks/$($task.id)/applications" Post $student @{
        message = 'Synthetic application.'
        checkedVerificationBadge = $true
        checkedRatingSummary = $true
    }
    Invoke-TaskMate "tasks/$($task.id)/applications/$($application.id)/accept" Post $faculty @{} | Out-Null
    $thread = (Invoke-TaskMate 'messages' Get $faculty) | Where-Object { $_.taskId -eq $task.id }
    $path = "messages/$($thread.id)"
    if (@((Invoke-TaskMate $path Get $faculty).messages).Count -ne 0) {
        throw 'The new conversation should have no messages.'
    }

    $first = Invoke-TaskMate "$path/send" Post $faculty @{ body = 'Synthetic first message.' }
    $history = Invoke-TaskMate $path Get $student
    if (@($history.messages).Count -ne 1 -or $history.messages[0].id -ne $first.id) {
        throw 'The recipient could not load the first message.'
    }

    $second = Invoke-TaskMate "$path/send" Post $student @{ body = 'Synthetic reply.' }
    $after = [Uri]::EscapeDataString(([DateTimeOffset]$first.createdAt).ToOffset([TimeSpan]::FromHours(8)).ToString('o'))
    $updates = @(Invoke-TaskMate "$path/updates?after=$after" Get $faculty)
    if ($updates.Count -ne 1 -or $updates[0].id -ne $second.id) {
        throw 'The updates endpoint should return only the reply after the supplied timestamp.'
    }

    $adminResponse = Invoke-WebRequest "$base/api/v1/$path" -Headers $admin -SkipHttpErrorCheck
    if ($adminResponse.StatusCode -ne 403) {
        throw 'Private message history must be unavailable to an administrator.'
    }
    Write-Output 'Passed: empty conversation, history, filtered updates, and participant authorization.'
}
finally {
    foreach ($headers in $sessions) {
        Invoke-TaskMate 'auth/logout' Post $headers | Out-Null
    }
}
