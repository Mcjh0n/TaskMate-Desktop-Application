# TaskMate assessed workflow ERD

This diagram covers faculty verification, task submission, and administrator moderation for the final demonstration.

```mermaid
erDiagram
    ASP_NET_USERS ||--o{ TASKS : posts
    ASP_NET_USERS ||--o{ TASK_REVIEW_DECISIONS : reviews
    TASKS ||--o{ TASK_REVIEW_DECISIONS : records

    ASP_NET_USERS {
        uuid Id PK
        string AccountType
        string VerificationStatus
        bool IsAdministrator
        string EmployeeId
        string DepartmentUnit
    }

    TASKS {
        uuid Id PK
        uuid PosterId FK
        string Title
        string Status
        int SubmissionRevision
        uuid ReviewedBy
        timestamptz ReviewedAt
        string ReviewNote
    }

    TASK_REVIEW_DECISIONS {
        uuid Id PK
        uuid TaskId FK
        uuid ReviewerId FK
        int SubmissionRevision
        string Decision
        timestamptz ReviewedAt
        string Note
    }
```

- `Tasks.PosterId` links the submitted task to the same faculty account the administrator verified.
- `TaskReviewDecisions.TaskId` and `TaskReviewDecisions.ReviewerId` reference the task and administrator. The unique index on `(TaskId, SubmissionRevision)` permits one decision per submission.
- Resubmission increments `Tasks.SubmissionRevision` and restores pending review. Older decision records remain available. The desktop includes the submission revision from the review screen when it sends a decision.
- The task status and current review fields change in the same PostgreSQL transaction as the history row. Student Browse selects approved tasks. Detailed history is available through the administrator API.
- The migration initializes existing task revisions to 1 and retains existing task-level review fields. Existing reviews do not receive retroactive history rows.
