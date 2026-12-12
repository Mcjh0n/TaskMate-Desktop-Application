# TaskMate final verification record

| Item | Record |
|---|---|
| Dates | December 12, 2026 for the workflow rehearsals. December 13, 2026 for the final submission test run. |
| Submitted build | TaskMate Desktop 1.4.4 and ASP.NET Core API, self-contained Windows x64 |
| Assessed scope | Administrator verification of a faculty account, followed by moderation of a task submitted by that account |
| Advanced capability | Option A. PostgreSQL commits the task status, current review fields, and linked decision record together. |
| Test environment | Local Windows workstation, isolated PostgreSQL 19, and synthetic accounts |
| Automated results | The final submission run passed 6 domain tests and 7 PostgreSQL integration tests with zero failures or skips. The release package contains both `.trx` result files under `Verification`. |

## Acceptance results

The IDs match the approved Project Scope Reconciliation sheet. The sheet captures the planned scope. This record captures the results of executing it.

| ID | Scenario | Observed result | Evidence |
|---|---|---|---|
| 1 | Verify faculty | The administrator verified the pending faculty account. A fresh read returned the verified status for that account. | Passed in PostgreSQL integration and desktop rehearsal |
| 2 | Refuse posting by a pending faculty account | The desktop disabled posting. The API denied a valid submission, and the database contained no new task for the account. | Passed in PostgreSQL integration and desktop rehearsal |
| 3 | Verify, then submit | The same faculty account submitted a task. It entered the admin queue as pending with that faculty account as poster and stayed out of student Browse. | Passed in PostgreSQL integration and desktop rehearsal |
| 4 | Approve and publish | Approval persisted the approved task and its linked decision. The administrator reopened the reviewer, submission number, timestamp, and reason in Reviewed tasks. A verified student found the task in Browse. | Passed in PostgreSQL integration and desktop rehearsal |
| 5 | Validate the reason | Rejection without a reason returned a validation error. The task stayed pending and no decision row was created. | Passed in PostgreSQL integration and desktop rehearsal |
| 6 | Roll back a failed history write | A temporary constraint in the isolated test database forced the decision insert to fail after the task update. The endpoint returned HTTP 503. Fresh reads showed the task still pending, review fields empty, no decision or notification, and no student listing. | Passed in PostgreSQL integration |
| 7 | Reopen after restart | A fresh desktop rehearsal process reopened the same decision and student listing after the published API restarted against the same database. | Passed in desktop rehearsal using the published desktop assemblies and API |
| 8 | Resubmit after requested changes | The updated task returned to pending review while its earlier decision remained available. Moderation from the previous revision was rejected. | Passed in PostgreSQL integration |

The integration tests also verified that two concurrent moderation requests produce one decision and one notification, and that students cannot retrieve the administrator’s decision history.

## Release checks

- The published desktop executable opened in Windows without Visual Studio and displayed the title **TaskMate Desktop 1.4.0**. The workflow rehearsal used the published Avalonia assemblies in an isolated process against the published API.
- Desktop 1.4.1 adjusts the startup window to the monitor’s usable area. The published update opened with the title bar visible on the same Windows workstation, and the native **Minimize** and **Close** buttons both worked.
- The 1.4.4 desktop view check verified that the administrator can open the pending faculty account, see its name and sign-in email, and access **Verify**.
- The API health endpoint returned HTTP 200 with a connected database and HTTP 503 with an unavailable database after PostgreSQL stopped. The desktop stayed open and reported the API as unavailable during a separate offline check.
- The idempotent release SQL ran twice against the demonstration database. Existing task-level metadata remains after migration. Linked history begins with decisions made after the migration.
- The tests and release checks ran on the development workstation. Use the README to configure PostgreSQL on another computer. The full scope sheet and instructor’s approval reply belong in the private course submission.
