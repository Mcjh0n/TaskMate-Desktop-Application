# TaskMate final demo script

Use [TaskMate Desktop 1.4.4](https://github.com/Mcjh0n/TaskMate-Desktop-Application/releases/tag/v1.4.4). Plan for 8–10 minutes for the assessed demo. Allow extra time for the supporting walkthrough if presenting it in full. The speaking assignments below are suggestions. Use the same faculty account and task throughout the verification, moderation, and completion walkthrough.

| Presenter | Segment | Suggested time |
|---|---|---|
| Law Achacoso | Introduction and administrator verification | 2 minutes |
| Nestor Benitez | Faculty submission, administrator moderation, and student Browse | 3 minutes |
| John Mark Fuentes | Application, agreement, task completion, and payment status | 3–4 minutes |
| John Mark Fuentes | Rollback test and closing | 2 minutes |

## Before presenting

- Start PostgreSQL and the published API, then open the desktop app and check that it shows **Connected**. Follow the [setup walkthrough](../README.md#prepare-the-moderation-demo).
- Use a fresh demo database for the presentation. Check that `admin.demo@example.test` has administrator access, `faculty.demo@example.test` is pending, and `student.demo@example.test` is verified. Use your team's configured demo password.
- Open PowerShell in the solution folder. Set `TASKMATE_TEST_POSTGRES` in that terminal to your isolated test PostgreSQL connection string. The test role needs permission to create a temporary database. Stage the command below without displaying the connection string on the projector.
- Keep the [verification record](final-verification.md) and the [recorded integration test results](https://github.com/Mcjh0n/TaskMate-Desktop-Application/releases/tag/v1.4.4) open as backup evidence.

## 1. Administrator verifies a faculty account · Law

| Do this | Say this |
|---|---|
| Start on the sign-in screen. | “Good day. We’re Law Achacoso, Nestor Benitez, and John Mark Fuentes. TaskMate is a campus task marketplace for the CMU community. We’ll show our two administrator workflows, follow the approved task through completion, and then demonstrate what happens if a moderation write fails.” |
| Sign in as the demo faculty member. Point to the pending status and the sidebar, where **Post a task** is unavailable. | “This faculty account is pending. It can sign in, and it becomes eligible to post after an administrator verifies it.” |
| Click the **Settings** gear next to the name at the bottom of the sidebar, then **Sign out**. Sign in as the demo administrator. Open **Review queue → Accounts → Review account** next to Demo Faculty Member. | “Here’s the same faculty account in the verification queue. The administrator reviews its employee ID and department. We’re using synthetic details for this demo.” |
| Click **Verify**. Point to **Account verification decision recorded**. Then use **Settings → Sign out** and sign in again as the same demo faculty member. Point to the verified status and **Post a task**. | “The administrator has verified the account. On the next sign-in, the same faculty member can now post a task. Nestor will submit one so we can see how it moves into the moderation queue.” |

## 2. Administrator moderates the faculty member’s task · Nestor

### Submit the task as faculty

Click **Post a task** and use these values. Leave the deadline and optional notes blank.

| Field | Enter or select |
|---|---|
| Task title | `Final Demo - Proofread a Workshop Handout` |
| Description | `Proofread a two-page campus workshop handout and return a copy with suggested edits.` |
| Category | **Writing and editing** |
| Work type | **One-time gig / task** |
| Budget | `500` |
| Payment timing | **Upon completion** |
| Work location | **Remote** |
| Schedule | **Flexible hours** |

Click **Submit for administrator review**. Show **Task submitted for review**.

> “This is the task from the faculty account we just verified. It enters the administrator’s queue as pending. Students can see it in Browse after approval.”

### Approve the task and show the evidence

| Do this | Say this |
|---|---|
| Use **Settings → Sign out**, then sign in as the demo administrator. Open **Review queue → Tasks → Review task** beside the demo listing. Point to the poster, pending status, and task terms. | “The queue links the task to the same faculty member. As administrator, I can review the work description, budget, and schedule before deciding.” |
| While the task is pending, click **Reject** with the reason blank. Point to the validation message and the pending status. | “The system requires a reason for rejection. The task remains pending.” |
| In the reason field, type `Reviewed the work description, budget, and schedule.` Click **Approve**. | “I’m approving this submission. TaskMate saves the approved status and its linked decision record together in one PostgreSQL transaction.” |
| Click **Reviewed tasks → View decision history** for the same title. Point to the decision, reviewer, timestamp, submission number, and note. | “Here’s the saved audit trail. It shows who made the decision, when it was made, and which submission it applies to.” |
| Close the published desktop app, reopen it, sign in as the administrator, and reopen the same task under **Reviewed tasks → View decision history**. | “The decision survived a normal shutdown and restart.” |
| Sign out through **Settings** and sign in as the demo student. Open **Browse tasks**, search for `Final Demo - Proofread a Workshop Handout`, and click **Search**. Point to the matching card. Leave the student signed in. | “The approved task is now visible to the student. John Mark will use this same listing to show what happens after approval.” |

## 3. Complete the approved task · John Mark

This supporting walkthrough follows the same approved task. Use it if time permits before the rollback test. Use **Final Demo - Proofread a Workshop Handout** for every step. To switch accounts, click the **Settings** gear beside your name, click **Sign out**, and sign in as the role listed below. Use the demo accounts and simulate the delivery and payment.

| Role and clicks | Say this |
|---|---|
| **Student.** From the listing Nestor just opened in Browse, click **View details**. Review the poster’s verification status and rating summary. Under **Apply for this task**, enter `I’m available to proofread the handout and return a copy with suggested edits.` Leave **Proposed amount** blank. Check both review boxes, then click **Submit application**. Point to the submitted application state. | “The student checks the information about the poster and applies at the listed budget of ₱500.” |
| **Faculty.** Open **My posted tasks → View details** for the handout. Select **Demo Student** under **Applications**, then click **Accept and start agreement**. The agreement opens. Use **Open agreement** on the task page if you need to reopen it. | “The faculty member accepts the application. That starts an agreement for this student and this task.” |
| **Faculty.** Click **Propose terms**. Check that the amount is ₱500, payment timing is **Upon completion**, and the work description comes from the posting. The posting has no deadline, so use the **Due date** calendar and choose tomorrow. Click **Save terms** once. Point to the message that the other participant’s confirmation is pending. | “Saving the proposal confirms it for the faculty member. The student still needs to confirm this version.” |
| **Student.** Open **Agreements & payments → View agreement** for the handout. Review the work, amount, and due date, then click **Confirm current terms**. Point to **Agreed**. Click **Mark work delivered** to simulate returning the edited handout. | “The student confirms the same terms, which locks the agreement. We’ll now simulate delivery of the proofreading work.” |
| **Faculty.** Open **Agreements & payments → View agreement** for the handout. Point to the delivery message, then click **Record completion**. Scroll to **Payment status**, enter `500` in **Amount paid**, select today under **Paid on**, choose **Cash** under **Payment method**, and click **Record payment sent**. Open **My posted tasks** and point out the task’s **Completed** badge. | “The faculty member records the work as complete and records the simulated ₱500 payment. In actual use, payment goes directly between participants. TaskMate records its status.” |
| **Student.** Open **Agreements & payments → View agreement** for the handout. Under **Payment status**, enter `500` in **Amount received** and click **Confirm payment received**. Point to the `confirmed_received` entry and the message that the task is complete. | “The student confirms receipt of the agreed amount. The task is complete, and its payment status is saved.” |

If time allows, the student can open **Ratings & feedback → Rate task**, choose a star rating, and click **Submit rating**. If an agreement page was already open when the other participant acted, click **Refresh agreement** to load the latest state.

> “We’ve followed the approved task from application to completion. Next we’ll run a separate test that forces a moderation write to fail and checks that PostgreSQL rolls back the approval.”

## 4. Demonstrate the rollback test · John Mark

1. **Say** “Our advanced capability is transactional moderation. We’re running a test that lets the task update execute, then forces PostgreSQL to reject the decision-history insert. The test uses its own temporary database.”
2. **Switch** to the prepared PowerShell window and run the single test from the solution folder.

   ```powershell
   dotnet test tests/TaskMate.Moderation.Tests -c Release --filter 'FullyQualifiedName~History_insert_failure_rolls_back_the_task_update_and_keeps_task_out_of_browse'
   ```

3. **While it runs**, say “The test sends a valid approval. It expects HTTP 503 after the forced write failure. It then reads the database again to verify the task is still pending, its review fields are empty, and there’s no decision record or review notification. It also verifies that the student still cannot find the task.”
4. **Point** to the result showing one passed test, zero failures, and zero skips. Say “A passing test means the forced failure occurred and every rollback check passed. The database kept the task in the same state it was in before the attempted approval.”
5. **Close** with “We verified the faculty account, approved its task, and followed that task through completion. The rollback test showed that a failed write leaves a separate test task pending.”

If the live test cannot run or reports a skip, show acceptance scenario **6** in the verification record alongside the recorded passing result. Say “This is the recorded run against isolated PostgreSQL.”
