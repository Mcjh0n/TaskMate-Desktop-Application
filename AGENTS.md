# TaskMate Desktop project rules

## Product context

TaskMate serves the Central Mindanao University community. It helps students find suitable side jobs and eligible people or organizations post them. The system records agreements and payment status only. Payment moves directly between users; TaskMate never processes, holds, recovers, or guarantees money. Verification, ratings, and administrator review inform decisions and do not guarantee safety or trustworthiness.

## Roles and access

- Student accounts use the Student type. Unverified or pending students may preview Browse when TaskMate:StudentVerification:UnverifiedStudentsCanBrowse is enabled. Applying requires verified status. Verified students may post when TaskMate:StudentsCanPost is enabled.
- Faculty and staff register with employee ID and department/unit and must be verified manually. Verified faculty/staff may post and cannot apply.
- Office or organization representatives provide organization, position, and supporting information. They may post after administrator approval and cannot apply.
- Administrator status is separate from account type. Never accept it from a registration request or mass assignment. Provision administrators only through a dedicated maintenance CLI command.

## Security and privacy

- The Avalonia client calls the ASP.NET Core API. Only the API connects to PostgreSQL. Never put database credentials in the desktop client.
- Validate all incoming API data. Use explicit request/response contracts and allow-lists for writes.
- Never mass-assign administrator status, verification status, institutional email, or class schedule.
- Show raw identity fields only to the account owner and administrators. Class schedules are private to the owning student; never include them in poster views, public profiles, shared API responses, or administrator summaries.
- Do not add ID-document or face-photo uploads. Use synthetic sample data only.
- Never place messages, private notes, evidence, identity data, or verification codes in logs or notifications.

## Workflow rules

- Every new or resubmitted task stays pending until an administrator approves, rejects, or requests changes. Do not add automated risk scores, screening records, auto-approval, or system-generated blocks.
- The TaskMate client and API record agreement/payment status. They do not move funds.
- Keep undecided policies and provisional lists configurable in TaskMateOptions and API configuration rather than hard-coding them into UI or controllers.
- Keep permissions based on task/agreement participant IDs, not account type alone.
- Messages are append-only and private to the task/application participants. Admins do not get a conversation-browse endpoint.

## Development

- Preserve the existing TaskMate behavior while converting pages to native Avalonia screens and protected API workflows.
- Add or update domain and API tests when behavior changes. Build the full solution after changes.
- Do not start a long-running development server; the developer runs it locally.
- Keep user-facing copy in plain English and use synthetic data only.
