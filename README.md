# TaskMate Desktop

A standalone TaskMate solution with a native Avalonia desktop client, an ASP.NET Core API, and PostgreSQL persistence.

The desktop client communicates with the API over HTTP. PostgreSQL credentials remain on the API server and are never shipped in the desktop app.

## ITSD81 final project submission

The demo covers administrator verification of a faculty account and administrator moderation of a task submitted by that same account. The approved Option A capability saves the moderation decision and task status together in PostgreSQL.

| Deliverable | Location |
| --- | --- |
| Complete source solution | [TaskMate.sln](TaskMate.sln), [source](src), and [database migrations](src/TaskMate.Infrastructure/Persistence/Migrations) |
| Project Scope Reconciliation | [Public copy of the approved scope sheet](docs/project-scope-reconciliation.pdf). The instructor copy includes student IDs and can be paired with the instructor’s approval reply. |
| Updated ERD | [Moderation ERD](docs/moderation-erd.md) |
| Acceptance and automated tests | [Verification record](docs/final-verification.md), [domain tests](tests/TaskMate.Domain.Tests), and [PostgreSQL integration tests](tests/TaskMate.Moderation.Tests) |
| Self-contained Windows x64 build | [TaskMate Desktop 1.4.4 ZIP](https://github.com/Mcjh0n/TaskMate-Desktop-Application/releases/download/v1.4.4/TaskMate-Desktop-1.4.4-win-x64.zip) |
| Demonstration | [Watch on Google Drive](https://drive.google.com/file/d/1EUmSMdmtfI_jo012ZSFVSEd_R_DHXnd7/view?usp=drive_link) · [Download MP4 from GitHub](https://github.com/Mcjh0n/TaskMate-Desktop-Application/releases/download/v1.4.4/TaskMate-Demonstration.mp4) |

The [v1.4.4 release](https://github.com/Mcjh0n/TaskMate-Desktop-Application/releases/tag/v1.4.4) includes the Windows package and the video. The package also contains the setup instructions and xUnit result files.

## Run the Windows release

Extract the ZIP and open PowerShell 7 in the extracted directory. For a fresh local demo, copy `.env.example` to `.env` and set `TASKMATE_POSTGRES_PASSWORD` to a local password. Start PostgreSQL and apply the bundled schema:

```powershell
docker compose up -d --wait postgres
Get-Content -Raw .\database\taskmate-postgresql.sql |
    docker compose exec -T postgres psql -U taskmate -d taskmate -v ON_ERROR_STOP=1
```

Set the API connection and provision the synthetic accounts once on the fresh database. Choose a demo password of at least 12 characters with uppercase, lowercase, a number, and a symbol.

```powershell
$dbPassword = (Get-Content .env -Raw | ConvertFrom-StringData).TASKMATE_POSTGRES_PASSWORD
$env:ConnectionStrings__TaskMate = "Host=127.0.0.1;Port=5433;Database=taskmate;Username=taskmate;Password=$dbPassword"
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:TASKMATE_DEMO_PASSWORD = Read-Host 'Choose a local demo password' -MaskInput
.\Tools\TaskMate.AdminCli.exe seed-demo-accounts --pending-faculty
.\Tools\TaskMate.AdminCli.exe seed-demo-admin
Remove-Item Env:TASKMATE_DEMO_PASSWORD,Env:ASPNETCORE_ENVIRONMENT
$env:ASPNETCORE_URLS = 'http://localhost:5180'
Set-Location Api
.\TaskMate.Api.exe
```

Once `http://localhost:5180/api/v1/health` reports a connected database, open `Desktop/TaskMate.Desktop.exe` from the extracted directory. [Prepare the moderation demo](#prepare-the-moderation-demo) lists the demo email addresses and review steps. The release bundles the .NET runtime. PostgreSQL runs separately, and registration uses SMTP for real email delivery. If you use existing PostgreSQL, apply the included SQL to a database you prepared and substitute its connection details in the command above.

## Requirements

- .NET 10 SDK for building, migrations, tests, and account provisioning
- Docker Desktop for the isolated Compose database, or a local PostgreSQL server
- Windows x64 for the published desktop app and API

## Start PostgreSQL

From this folder, run:

    Copy-Item .env.example .env
    # Set TASKMATE_POSTGRES_PASSWORD in .env to a local-only password.
    docker compose up -d postgres

Compose binds its PostgreSQL container to localhost port 5433 so it can coexist with the local PostgreSQL service on port 5432. Its password is read from `.env`, which Git ignores. Keep it local. To use a local PostgreSQL instance, set ConnectionStrings__TaskMate in the API process environment with its connection details.

Apply the database migrations from the solution folder:

    dotnet tool restore
    $env:ASPNETCORE_ENVIRONMENT = "Development"
    $env:TASKMATE_POSTGRES_PASSWORD = (Get-Content .env | ConvertFrom-StringData).TASKMATE_POSTGRES_PASSWORD
    $env:ConnectionStrings__TaskMate = "Host=localhost;Port=5433;Database=taskmate;Username=taskmate;Password=$env:TASKMATE_POSTGRES_PASSWORD"
    dotnet ef database update --project src/TaskMate.Infrastructure --startup-project src/TaskMate.Api

The full schema is tracked in EF Core migrations and an idempotent PostgreSQL script at `database/taskmate-postgresql.sql`.

## Run the API

    dotnet run --project src/TaskMate.Api

The development API listens on http://localhost:5180. Its readiness endpoint is http://localhost:5180/api/v1/health, and the OpenAPI document is available at http://localhost:5180/openapi/v1.json.

For a non-development environment, provide ConnectionStrings__TaskMate through a secret manager or environment variable. Never put production credentials in this repository or the desktop app.

## Run the desktop client

    dotnet run --project src/TaskMate.Desktop

Set TASKMATE_API_URL if the API is hosted at a different address. The default is http://localhost:5180/.

## Publish the Windows build from source

From the solution folder, publish the desktop, API, and maintenance CLI with the Windows x64 runtime:

    dotnet publish src/TaskMate.Desktop -c Release -r win-x64 --self-contained true -o artifacts/TaskMate-Final-win-x64/Desktop
    dotnet publish src/TaskMate.Api -c Release -r win-x64 --self-contained true -o artifacts/TaskMate-Final-win-x64/Api
    dotnet publish src/TaskMate.AdminCli -c Release -r win-x64 --self-contained true -o artifacts/TaskMate-Final-win-x64/Tools

Prepare PostgreSQL and apply the migrations before starting the published API. If you have only the release package, run the included `database/taskmate-postgresql.sql` with `psql` against the prepared database. From the release folder, set the connection string for your local PostgreSQL instance and start the API:

    $env:ConnectionStrings__TaskMate = 'Host=localhost;Port=5433;Database=taskmate;Username=taskmate;Password=YOUR_LOCAL_PASSWORD'
    $env:ASPNETCORE_URLS = "http://localhost:5180"
    Set-Location Api
    .\TaskMate.Api.exe

After `http://localhost:5180/api/v1/health` reports a connected database, open `Desktop/TaskMate.Desktop.exe` from the release folder. For a different API port, set `TASKMATE_API_URL` in the shell that launches the desktop app. Keep the published folders intact. The executables include the .NET runtime. PostgreSQL runs separately, and SMTP is needed for real email delivery during registration.

## Provision an administrator

Administrator status is never accepted during registration. Register and verify an account first, then grant administrator access from a trusted maintenance shell:

    $env:TASKMATE_POSTGRES_PASSWORD = (Get-Content .env | ConvertFrom-StringData).TASKMATE_POSTGRES_PASSWORD
    $env:ConnectionStrings__TaskMate = "Host=localhost;Port=5433;Database=taskmate;Username=taskmate;Password=$env:TASKMATE_POSTGRES_PASSWORD"
    dotnet run --project src/TaskMate.AdminCli -- grant-admin admin@cmu.edu.ph

Do not use the local development password outside a private development environment. The CLI also provides the manual `prune-notifications [retention-days]` maintenance command; notification retention is unset by default.

For local workflow testing only, create synthetic Student, Faculty/Staff, and Organization accounts with a shared password you choose. These verified fixtures let you exercise student application and poster task flows:

    $env:ASPNETCORE_ENVIRONMENT = "Development"
    $env:TASKMATE_POSTGRES_PASSWORD = (Get-Content .env | ConvertFrom-StringData).TASKMATE_POSTGRES_PASSWORD
    $env:ConnectionStrings__TaskMate = "Host=localhost;Port=5433;Database=taskmate;Username=taskmate;Password=$env:TASKMATE_POSTGRES_PASSWORD"
    $env:TASKMATE_DEMO_PASSWORD = "ChooseA_Strong_TestPassword1!"
    dotnet run --project src/TaskMate.AdminCli -- seed-demo-accounts

The command refuses to run outside Development and does not alter existing accounts. These accounts are synthetic development fixtures, not study participants or evaluation data.

To exercise the administrator workspace locally, create one separate synthetic admin account with the same development-only password:

    dotnet run --project src/TaskMate.AdminCli -- seed-demo-admin

This command also refuses to run outside Development, does not alter an existing account, and grants admin access only through the trusted administrator provisioner. Keep the account in a private local development database.

## Prepare the moderation demo

Use a separate demo database and apply the schema. Run `seed-demo-accounts --pending-faculty` in place of `seed-demo-accounts`, then run `seed-demo-admin`. The faculty fixture can sign in and begins in Pending status. The student fixture is already verified. Use the password you set in `TASKMATE_DEMO_PASSWORD`.

| Role | Demo email |
|---|---|
| Administrator | `admin.demo@example.test` |
| Faculty | `faculty.demo@example.test` |
| Student | `student.demo@example.test` |

1. As the administrator, open **Review queue → Accounts** and verify the demo faculty account.
2. Sign in as that faculty account, submit one task, and locate it in the admin’s **Tasks** queue.
3. As administrator, try **Reject** with an empty reason. Confirm the task stays pending, then approve it.
4. Open **Reviewed tasks → View decision history** and check the submission number, reviewer, and timestamp. Sign in as the student and find the same task in **Browse tasks**.
5. Relaunch the published desktop app. Reopen the task under **Reviewed tasks** and check its saved decision.

Use the PostgreSQL rollback test as failure evidence. Existing decisions recorded before the history migration retain their task-level review metadata, and the history starts with the next recorded decision.

## Database migrations

The API does not migrate the database automatically at startup. After adding or changing persistence models, create and apply an EF Core migration:

    dotnet tool restore
    dotnet ef migrations add MigrationName --project src/TaskMate.Infrastructure --startup-project src/TaskMate.Api --output-dir Persistence/Migrations
    dotnet ef database update --project src/TaskMate.Infrastructure --startup-project src/TaskMate.Api

## Solution layout

- src/TaskMate.Desktop — Avalonia native desktop client using MVVM
- src/TaskMate.Api — ASP.NET Core HTTP API and API composition
- src/TaskMate.Contracts — request and response contracts shared by the API and desktop client
- src/TaskMate.Domain — account roles, verification states, and access policy
- src/TaskMate.Application — configurable TaskMate workflow options
- src/TaskMate.Infrastructure — PostgreSQL and ASP.NET Core Identity persistence
- tests/TaskMate.Domain.Tests — domain policy tests
- tests/TaskMate.Moderation.Tests — PostgreSQL integration tests for verification and task moderation

See the [moderation ERD](docs/moderation-erd.md) and [final verification record](docs/final-verification.md).

## Implemented workflows

- Registration, email verification, sign-in, and account-specific verification
- Task browsing, four-step offer review, schedule fit, posting, editing and resubmission, and manual administrator review
- Applications, agreement version and confirmation, cancellation, completion, and direct-payment status records
- Owner-only class schedules and identity details; administrator-only identity review
- Participant-only private messaging, read/unread tracking, and fixed-copy notifications
- Agreement ratings, configured visibility, administrator rating moderation, participant reports, private evidence, and administrator report decisions
- Administrator provisioning and optional manual notification pruning through the maintenance CLI

The desktop client has no PostgreSQL credentials; only the API connects to the database. Payments remain between users; TaskMate records agreement and payment status only. Verification, ratings, and review inform decisions and do not guarantee safety or trustworthiness. New and resubmitted tasks require an administrator decision; automated risk scoring and auto-approval are disabled. Provisional workflow rules and option lists remain editable in `TaskMate` configuration.

Identity fields are returned only by owner- or administrator-authorized endpoints. Class schedules are owner-only and are not included in poster views or shared response contracts. Report evidence is stored outside the public webroot and downloaded only through an authorized API route. No ID-document or face-photo uploads are used.

## Validate the solution

    dotnet build TaskMate.sln
    dotnet test TaskMate.sln

After changing persistence models, add a migration and update the database with the commands above. The API does not migrate the database automatically at startup. PostgreSQL is required for the database health check and end-to-end workflow use.

To run the moderation integration tests, set `TASKMATE_TEST_POSTGRES` to a connection string for an isolated local PostgreSQL server. The test role needs permission to create databases. The fixture creates and removes its own uniquely named database, applies migrations, and starts a loopback API. Without the variable, these tests are skipped.

    $env:TASKMATE_TEST_POSTGRES = $env:ConnectionStrings__TaskMate
    dotnet test tests/TaskMate.Moderation.Tests -c Release

For the single rollback demonstration, run this in the same PowerShell window after setting `TASKMATE_TEST_POSTGRES`:

    dotnet test tests/TaskMate.Moderation.Tests -c Release --filter 'FullyQualifiedName~History_insert_failure_rolls_back_the_task_update_and_keeps_task_out_of_browse'

Use an isolated test PostgreSQL instance when setting this variable. For the demonstration, rehearse the published build on the presentation computer. The desktop reports unavailable API connections and unsuccessful requests. The API health endpoint reports unavailable PostgreSQL connections.



