# TaskMate Desktop

A standalone TaskMate solution with a native Avalonia desktop client, an ASP.NET Core API, and PostgreSQL persistence.

The desktop client communicates with the API over HTTP. PostgreSQL credentials remain on the API server and are never shipped in the desktop app.

## Requirements

- .NET 10 SDK
- Docker Desktop for the isolated Compose database, or a local PostgreSQL server
- Avalonia templates are installed for this development environment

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

To create the portable Windows build in this folder:

    dotnet publish src/TaskMate.Desktop -c Release -r win-x64 --self-contained false -o artifacts/TaskMateDesktop-win-x64-redesigned-ui

Run `artifacts/TaskMateDesktop-win-x64-redesigned-ui/TaskMate.Desktop.exe` after starting the API. This build uses the installed .NET 10 runtime.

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



