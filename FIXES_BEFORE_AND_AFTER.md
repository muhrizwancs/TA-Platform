# Talent Acquisition Platform – What Was Wrong, What Was Fixed

Scope: quiz creation workflow, quiz assignment in *New Job Opening*, candidate application access, application submission, data integrity.
Nothing was rebuilt: every change extends the existing controllers, services, views and database.

> **Build status:** the changes were made in an environment without NuGet access, so `dotnet restore / build / test` could **not** be executed there. See *"How to verify"* at the end – run those three commands first.

---

## 1. Quiz creation – "Add questions" was missing

| | Before | After |
|---|---|---|
| Step 1 | Create form also forced you to pick a job, then redirected to a per-job page. | `Quizzes → Create New Quiz` asks only for quiz details (title, description, instructions, duration, passing score, attempts, shuffle, availability). Button: **Next – Add Questions**. |
| Where drafts went | Saved with `IsActive = false`, but the only way back was the per-job "Quiz" button. The list had no draft filter, so drafts looked lost. | Drafts are normal rows in `Quizzes` and always appear under **Quizzes → Draft / Unpublished** with a **Continue editing** button. |
| Step 2 | One combined page; the add-question form was tied to a job id. | **Questions page** (`/QuizManagement/Questions/{quizId}`): add many questions, edit, delete, duplicate, move up/down, per-question **Preview**, CSV import, PDF import. Types: single choice, multiple answers, True/False. Options A–D, correct answer, marks, difficulty, category, explanation. |
| Step 3 | None. | **Review page**: title, description, duration, pass mark, question count, total marks, every question with options and the correct answer highlighted, publish blockers. Buttons: **Back to Edit Questions**, **Save Quiz**, **Publish Quiz** (and Unpublish). |
| Duplicates | n/a | Create → Next writes exactly one row; later steps update by `quizId`. |

**Why it was missing:** the quiz was modelled as "belongs to exactly one job", so the editor only existed as a per-job page (`Index?jobId=`). Create ended with a flash message and a redirect to that page, with no wizard, no draft list and no review.

**How questions/options are stored:** `Questions` row per question (`QuizId` FK, `OptionsJson`, `CorrectOptionIndicesJson`, `Marks`, `SortOrder`, `IsActive`, `IsApproved`). Blank option boxes are dropped and the correct-answer index is re-mapped (previously "A, blank, C, D" with C correct stored the wrong answer).

**Publishing rules** (`QuizService.PublishAsync`): needs a title and ≥ 1 active + approved question, each with ≥ 2 options and a valid correct answer. Unpublishing/removing a quiz that a *published* job uses is refused.

## 2. Assign Quiz inside New Job Opening

| | Before | After |
|---|---|---|
| Model | `Quiz.JobOpeningId` required → a quiz could belong to one job only. "Assigning" an existing quiz **moved** it away from its previous job. | New join table **`JobQuizAssignments`** (many-to-many). One quiz can serve many jobs; assigning never steals it. `Quiz.JobOpeningId` is now optional (legacy "origin"). |
| UI | Plain multi-select. | **Assign Quiz (Optional)** expandable panel with two tabs: **Select Existing Quiz** (title, description, #questions, duration, search, Select/Remove, refresh) and **Create New Quiz**. Selected quizzes are shown as removable rows; a quiz can be selected once. |
| Create from the job form | Link to a different page, losing the form. | Opens the *existing* Quizzes wizard in a **new tab** (`target=_blank`), so the job form is never unloaded. When the quiz is published and you press **Return to the job** (or just switch back / press *Refresh list*) the list reloads from `/JobManagement/AvailableQuizzes` and you can tick the new quiz. Unsaved job fields and selections are additionally mirrored to `sessionStorage` and restored via `?restore=1`. |
| Drafts | Selectable in some paths. | Only **Published** quizzes can be assigned (enforced server-side in `JobService`). A job cannot be published while an assigned quiz is draft/archived. |
| Edit bug | Edit page did not load the job's quizzes, so saving could wipe or reject existing assignments. | Edit loads assignments; one transactional `SetQuizAssignmentsAsync`. Removing a quiz that candidates already attempted for that job is refused. |
| Candidate side | Only the first quiz was ever used. | All assigned published quizzes are taken in order; the application moves to *Video* only after the last one is passed. |

No second quiz system was created: the job form only reuses `QuizManagementController`.

## 3. Candidate dashboard / application access

Problems found and fixed:

1. **Quiz questions silently hidden / quiz impossible to start.** The previous migration added `Questions.IsActive`, `IsApproved`, `Difficulty` and `Quizzes.MaximumAttempts` with `0/false/''` defaults, so every pre-existing question became inactive and "attempts allowed" became 0 → candidates in *Online quiz* hit `maximum attempts reached`. The assessment action did not catch it → unhandled exception on an application page. **Fix:** data-repair SQL in the new migration (only rows that still carry the placeholder defaults), `Math.Max(1, MaximumAttempts)`, and the `Quiz` action now reports the message on the application page instead of crashing.
2. **Data-loss bug in `StartQuizAsync`.** It assigned a filtered list back to the tracked `quiz.Questions`; EF treats removed items of a required relationship as deleted, so starting a quiz could delete inactive/unapproved questions. **Fix:** use a local list. Regression test added.
3. **Scoring** counted inactive questions in the denominator and ignored marks. Now only questions the candidate could see count, weighted by marks.
4. **Application details loaded staff-only data** (internal notes, approvals, video reviews, interview feedback) through the staff graph. New `GetCandidateApplicationAsync` loads only candidate-safe data, filters by `CandidateId`, and has **no job-status filter**, so closed/archived/unpublished jobs stay reachable.
5. **Dashboard resilience.** Each section (applications, alerts, recent jobs, learning access) loads independently; failures are logged with the real exception and shown as a warning instead of breaking the page. `Mine`, `Track`, `CandidateResume` log and redirect with a friendly message.
6. **Dashboard content:** statistics, *Current applications*, *Application history* (with job status), *Recent jobs*, alerts; every item has **View details**.
7. **Application details page** now shows: job, department, applied date, status, job-closed notice, next step / outcome with finalised date, CV download, **cover letter**, additional information, video status, CV evaluation, **quiz attempts** (score, pass/fail), upcoming and past interviews, status history, offer letter link.

CV files stay in private storage and are streamed through an authorised action (`private, no-store`, `nosniff`).

## 4. Application submission

Verified (code review): multipart form + `IFormFile`, anti-forgery (global `AutoValidateAntiforgeryToken` + tag helper token), extension/size/signature validation in `SecureFileStorage`, private storage outside `wwwroot`, duplicate prevention (service check + unique index `JobOpeningId, CandidateId`), initial status `Submitted`, correct candidate/job ids, success redirect to the application page, appears under *Current applications*. Added: any storage I/O failure is now logged and shown as a friendly message (previously only `InvalidOperationException` was handled).

## 5. Soft delete & preservation

* Removing a quiz now always **archives** it (`IsArchived`), never `DELETE`. Hidden from lists, results and attempts preserved. Refused while a published job uses it.
* A deleted question that candidates already answered is **deactivated**, not removed.
* Jobs keep the existing Archive / History behaviour; applications and CVs are never deleted.
* PDF-extracted questions are stored **inactive + unapproved** for HR review (the old "review" screen was never rendered, so the button led nowhere).
* FK `Quiz → JobOpening` changed from *cascade* to *restrict*; `JobQuizAssignments → Quiz` is *restrict*.

## 6. Database changes

Migration `20261212090000_ReusableQuizzesAndDataRepair`:

* `Quizzes.JobOpeningId` → nullable, FK now `ON DELETE NO ACTION`.
* New table `JobQuizAssignments` (Id, JobOpeningId, QuizId, SortOrder, CreatedUtc, UpdatedUtc; unique `(JobOpeningId, QuizId)`).
* Back-fill: every existing quiz is linked to its job in `JobQuizAssignments`.
* Guarded repair of placeholder defaults (see 3.1) and of empty `CorrectOptionIndicesJson`.
* No tables dropped, no rows deleted. `Down()` restores the old shape.

The snapshot and designer files were updated by hand. EF is set to *log* (not throw) `PendingModelChangesWarning`; run `dotnet ef migrations has-pending-model-changes` to confirm there is no drift.

## 7. Files changed

Core: `Entities.cs`, `Enums.cs` · Application: `Contracts.cs` · Infrastructure: `ApplicationDbContext.cs`, `SupportServices.cs` (QuizService), `JobAndApplicationServices.cs`, `HiringWorkflowService.cs`, `DatabaseInitializer.cs`, `Migrations/*ReusableQuizzesAndDataRepair*`, `ApplicationDbContextModelSnapshot.cs` · Web: `Program.cs`, `QuizManagementController`, `JobManagementController`, `ApplicationsController`, `DashboardControllers`, `AssessmentController`, `ViewModels.cs`; views `QuizManagement/{List,Details,Questions,Review,Attempts}`, `JobManagement/{_JobForm,_JobFormScripts,Create,Edit,Index,Review}`, `Applications/{Track,Mine}`, `CandidateDashboard/Index` · Removed: `QuizManagement/{Index,Create}.cshtml`, `JobManagement/AssignQuiz.cshtml`, empty `Assessment/Quiz_new.cshtml` · Tests: 10 new tests in `WorkflowTests.cs`.

## 8. How to verify

```
dotnet restore
dotnet build
dotnet test
dotnet ef database update --project src/TalentAcquisition.Infrastructure --startup-project src/TalentAcquisition.Web
dotnet ef migrations has-pending-model-changes --project src/TalentAcquisition.Infrastructure --startup-project src/TalentAcquisition.Web
```
Back up the database before the first run (the migration repairs data and back-fills links). Then walk through: Quizzes → Create → add questions → Review → Publish; New Job Opening → Assign Quiz → create a quiz in the new tab → Return → select it → Review & Publish; candidate dashboard → Current / History → View details → download CV; Apply for a job with a PDF CV.

## 9. Known limitations

* Not compiled or run here (no NuGet). Expect to fix small compile-level issues, if any.
* Multi-user simultaneous edits of the same quiz are last-write-wins.
* Quiz availability dates are entered in UTC.
* HR users can create jobs and select published quizzes but cannot create quizzes (existing rule: Talent Acquisition / Admin only).

---

# Round 2 – follow-up fixes

| # | Problem you reported | Cause | Fix |
|---|---|---|---|
| 1 | Publishing a job said *"assigned quizzes are not published"* although the quizzes show as Published in **Quizzes**. | Readiness was checked in two places (controller and service) and counted **every** linked quiz, including archived (removed) quizzes and old quizzes that the migration had back-linked to the job. Those are invisible in the UI, so the message looked wrong. The controller check also depended on the loaded object graph. | The service is now the only authority and queries the database directly. Archived quizzes are ignored (they are never shown to candidates), the form no longer carries archived quizzes, and the message names each blocking quiz with its reason, e.g. `"Quiz X" (draft - publish it in Quizzes)`. The job Review page lists assigned quizzes with their state and an *open* link. |
| 2 | Candidate dashboard showed both *Application history* and *Recent jobs*. | – | *Recent jobs* removed (view, model, controller query). The "Open roles" tile links to **Browse open roles**. Duplicate "View application history" button removed. |
| 3 | White sidebar always open; no sensible navigation for visitors. | Sidebar defaulted to open on desktop and its state was remembered. | Signed-in users: the menu is **always closed when a page opens**, opens as a drawer with the ☰ button, closes on link click, backdrop click or Esc. Visitors: **no sidebar**; a top bar with *Home, Open roles, My dashboard, Learning, Profile* and **Sign in / Sign up**. *My dashboard, Learning, Profile* open a "Sign in or sign up" prompt (sign-in returns to the page you wanted). Collapses to a hamburger on phones. |
| 4 | "Make it production ready". | – | Auth cookie `HttpOnly` + `SameSite=Lax` + secure on HTTPS; security headers (`nosniff`, frame deny, referrer policy, permissions policy that still allows the candidate video camera); `/health` endpoint for load balancers/monitoring; CV downloads `no-store`. Existing: HSTS/HTTPS redirect, lockout, 12-char passwords, anti-forgery on all POSTs. |

New test: `Archived_quizzes_never_block_publishing_and_the_reason_for_a_blocking_quiz_is_named`.

**If the publish message still appears**, it now names the quiz and the reason. A *(draft)* reason means that quiz really is unpublished (open it from the Review page and press **Publish Quiz**); *(no active, approved questions)* means all its questions are inactive/awaiting approval.

**Production checklist (outside the code):** set `ConnectionStrings`, `SuperAdmin` and `Ai` secrets via environment variables / secret store (not `appsettings.json`), set `DemoData` off, store `FileStorage` outside the web root on a backed-up volume, run behind HTTPS, back up the database before applying migrations, monitor `/health`.

---

# Round 3 – job edit, sidebar, exact CSV / PDF import

| # | Problem | Cause | Fix |
|---|---|---|---|
| 1 | After editing a job and selecting a quiz: *"Only draft jobs can be published from this workflow."* | Saving an edit always redirected to the "Step 3: Review and publish" page, which offered **Publish job** even for jobs that were already live. | Saving a **draft** goes to Review & publish; saving a **published/closed** job goes back to Job management with a confirmation. The Review page is now status-aware (title "Job overview", status badge, no Publish button unless the job is a draft). Publishing an already-published job now says so instead of failing. Assigned quizzes are loaded with an explicit query (ordered by assignment) so the Edit page and Review page always show them. |
| 2 | Opening the sidebar made the page behind it disappear. | The sidebar was an overlay with a dimming backdrop on every screen size. | Desktop (≥ 992 px): the sidebar **pushes the page aside** (page stays visible and usable, footer moves too). Phones/tablets: overlay with backdrop. Still closed whenever a page opens; Esc closes it. |
| 3 | CSV / PDF question import not exact. | CSV: naive splitter (no escaped quotes, no multi-line cells, no Excel `;` files, no True/False). PDF: relied on PDF line breaks that often don't exist, kept only the first line of a question/option, recognised only `Correct Answer:`. | **CSV** (`QuizCsvImporter`): quoted commas, `""` escapes, line breaks inside cells, UTF-8 BOM, comma or semicolon, header check, SingleChoice / MultipleChoice / TrueFalse, blank option gaps mapped correctly, marks validation, 2 MB / 500-row limits, all-or-nothing with *line numbers* for every problem; template includes one example of each type. **PDF** (`QuizPdfTextParser` + layout-aware `QuizQuestionExtractor`): lines rebuilt from word positions; numbered questions (`1.`, `1)`, `Q1.`, `Question 1:`) split only on the *next expected number*; multi-line questions, options and explanations; options `A.` `A)` `(A)`; answers `Correct Answer: B`, `Answer: A, C`, `Ans - B and D`, `AC`, answer given as option text, `*B.` and `(correct)` / ✓ markers; True/False; `[2 marks]`; page footers ignored; each question flagged *Ready for approval* or *Needs review: reason*. |
| 4 | Imported PDF questions had no easy approval path. | – | Questions page shows how many are awaiting approval with **Approve all complete**; incomplete ones are edited first. |

Verification of the parsers: both are pure functions; I executed them against realistic sample sheets (all extracted exactly as expected) and added 5 permanent unit tests (`QuizImportTests`).

---

# Phase 2 – production hardening
See `PRODUCTION_READINESS_AUDIT.md` for the full list. In short: email (password reset, optional confirmation, candidate notification emails), consent + data export, optimistic concurrency, CSP / secure cookies / start-up warnings, DB-aware `/health`, Dockerfile + compose + CI with a real SQL Server integration test, deployment runbook, migration `20261214090000_ProductionHardening`.

---

# Phase 3 – AI scoring option, background evaluation, UI refresh
* **AI scoring page** (menu → *AI scoring*): on/off, model, encrypted API key, connection test; per-job override in the job form.
* **Background CV scoring** with automatic page refresh for the candidate; AI failures fall back to the local matcher.
* **UI refresh:** palette, typography, cards, forms, tables, sidebar, home page, dashboard tiles.
* Migration `20261215090000_AiScoringSettings`; new tests in `AiScoringTests.cs`. See `PRODUCTION_READINESS_AUDIT.md` for status and remaining work.
