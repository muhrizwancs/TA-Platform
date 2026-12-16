# Talent Acquisition Platform (.NET 10 + SQL Server)

A complete implementation of the **Talent Acquisition & Hiring Process Flow** blueprint: all 13 steps, from job posting to onboarding, on ASP.NET Core MVC with SQL Server.

## 1. Run it (5 minutes)

**Prerequisites**
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- SQL Server - any ONE of:
  - **A. LocalDB** (installed with Visual Studio; default, nothing to configure)
  - **B. SQL Server Express / Developer** - change the connection string (see below)
  - **C. Docker** - `docker compose up -d`, then use the Docker connection string
- Internet access in the browser (Bootstrap is loaded from a CDN)

**Start**
```
run.bat            (Windows)      or      ./run.sh      (macOS/Linux)
```
or in Visual Studio: open `TalentAcquisition.slnx`, set **TalentAcquisition.Web** as startup project, press F5.
or: `dotnet run --project src/TalentAcquisition.Web --launch-profile http` then open http://localhost:5274

The database **`TalentAcquisitionPlatform`** and all tables are created automatically on first start (`Database:AutoInitialize`), then roles, learning modules and demo data are seeded (Development only).

**Connection strings** (`src/TalentAcquisition.Web/appsettings.json` -> `ConnectionStrings:DefaultConnection`)
```
A  LocalDB (default)  Server=(localdb)\MSSQLLocalDB;Database=TalentAcquisitionPlatform;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True
B  SQL Express        Server=.\SQLEXPRESS;Database=TalentAcquisitionPlatform;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True
C  Docker             Server=localhost,1433;Database=TalentAcquisitionPlatform;User Id=sa;Password=Your_strong_Passw0rd!;MultipleActiveResultSets=true;TrustServerCertificate=True
```
Start over any time by dropping the `TalentAcquisitionPlatform` database.

## 2. Accounts and roles

**Super Admin (exactly one, always created at startup).** Stored in SQL Server like every other user. Credentials come from `SuperAdmin` in `appsettings.json`:

| Email | Password |
|---|---|
| `superadmin@talentacquisition.local` | `SuperAdmin-ChangeMe-2026!` (set in `appsettings.Development.json`) |

Change both before real use. In production leave the password out of the file and set it with the environment variable `SuperAdmin__Password` (the app refuses to start if no Super Admin exists and no password is configured). The Super Admin cannot be created, disabled or duplicated from the UI.

**HR and other staff are created by the Super Admin:** sign in as Super Admin -> **Users** -> *Create staff user* (HR Department, Talent Acquisition, Management or Hiring Department with its department). The same page lets the Super Admin reset passwords and disable/enable any account.

**Candidates create their own account** on the public **Register** page and then sign in. Public registration can only ever create the Candidate role.

### Demo staff accounts (Development only)

Password for all: `DemoOnly-ChangeMe-2026!` (turn off with `DemoData:Enabled=false`)

| Role | Email | Responsible for |
|---|---|---|
| Talent Acquisition | demo.talentacquisition@talentacquisition.local | steps 1, 5, 7, 8, 10, 11 |
| Management | demo.management@talentacquisition.local | step 6 (video instruction + review) |
| Hiring Department | demo.hiringdepartment@talentacquisition.local | step 9 (department: Engineering) |
| HR | demo.hrdepartment@talentacquisition.local | step 12 (offer letter) |
| Candidate | demo.candidate@talentacquisition.local | steps 2-6, 13 (or register your own) |


## 3. Try the whole flow

Sample CVs are in `samples/`: `Sample_CV_Matching_DotNet.docx` (matches the demo ".NET Engineer" job) and `Sample_CV_NonMatching_Baker.docx` (gets "Not Qualified").

0. Optional: sign in as **Super Admin** -> *Users* -> create your own HR user.
1. Sign in as **Talent Acquisition** -> *Jobs & quizzes*: two jobs are already published, each with a quiz (step 1, 5).
2. Sign in as **Candidate** -> *Open roles* -> *Senior .NET Engineer* -> Apply with the matching CV (steps 2-3). The CV is evaluated instantly (step 4) and you land on the tracker with **Start the quiz**.
3. Quiz answers: pass (60%+) to continue; fail ends the process (step 5).
4. Record a **30-60 second video** with your webcam, or upload an MP4/WEBM (step 6).
5. **Talent Acquisition** -> *Applications*: review resume + quiz + video, approve (step 7). **Management** can leave a video review.
6. TA schedules the **TA interview** (virtual/physical), records feedback with *Recommend* (step 8) -> candidate is forwarded to the hiring department.
7. **Hiring Department** schedules and records the interview (step 9) -> *Final approval*.
8. TA clicks **Approve and forward to HR** (step 10) -> the candidate gets **learning portal access** (step 11).
9. **HR** clicks **Issue offer letter** (step 12). The candidate opens the printable letter and **Accepts** (step 13) -> becomes an *Employee* with ongoing learning.

Staff dashboards show a live funnel of all 13 steps and a personal **work queue**. Candidates see a 13-step tracker and alerts at each change.

## 4. How the 13 steps map to the code

| # | Step | Where |
|---|---|---|
| 1 | Job opening posted | `JobManagementController`, `JobForm` (skills, eligibility, min AI score, video instruction) |
| 2 | Apply & register | `AccountController`, `ApplicationsController.Apply` |
| 3 | CV upload | `SecureFileStorage` (PDF/DOCX, signature check, stored outside wwwroot) |
| 4 | AI resume evaluation | `HiringWorkflowService.EvaluateResumeAsync`, `ResumeEvaluators.cs`, `ResumeTextExtractor` |
| 5 | Online quiz | `QuizManagementController`, `AssessmentController.Quiz`, server-side grading, optional timer |
| 6 | Video submission | `Views/Assessment/Video.cshtml` (MediaRecorder, 30-60 s enforced), `ReviewVideoAsync` |
| 7 | TA review | `WorkflowController.TaDecision` |
| 8 / 9 | TA / Hiring dept interviews | `ScheduleInterviewAsync`, `RecordInterviewFeedbackAsync` |
| 10 | Final approval -> HR | `ForwardToHrAsync` |
| 11 | LMS pre-onboarding | `LmsAccess`, `LearningController`, seeded `TrainingModule`s |
| 12 | Offer letter | `OffersController`, `IssueOfferAsync`, printable `Letter` view |
| 13 | Onboarding & learning | `RespondToOfferAsync` + `Employee` role + Learning portal |

All status changes go through one state machine (`HiringWorkflowService.Allowed`), so steps cannot be skipped. Every change is written to status history, notifications and the audit log.

## 5. Configuration (`appsettings.json`)

- **`Ai:Provider`** - `Local` (default: offline skills/keyword matcher, no data leaves your server) or `Anthropic` (Claude scores the CV; set `Ai:ApiKey`, optionally `Ai:Model`). If the AI call fails it falls back to the local matcher. Note: with `Anthropic`, CV text is sent to Anthropic.
- **`Workflow:VideoMinSeconds / VideoMaxSeconds`** - default 30 / 60.
- **`Workflow:ExternalLmsUrl`** - link to a separate LMS; shown in the learning portal.
- **`FileStorage`** - upload folder (`App_Data/Uploads`) and size limits.

## 6. Notes and limits

- **Not compiled in the authoring environment** (no .NET SDK there). It was reviewed carefully and consistency-checked, but if your first build shows a compile error, send it to me and I'll fix it right away.
- The schema is created with `EnsureCreated`. When you start changing the model, switch to migrations: delete the DB, run `dotnet ef migrations add Initial --project src/TalentAcquisition.Infrastructure --startup-project src/TalentAcquisition.Web`, and replace `EnsureCreatedAsync` with `MigrateAsync` in `DatabaseInitializer`.
- Notifications are in-app only (no email/SMS yet). Video duration comes from the browser; add server-side probing (ffprobe) if you need to enforce it strictly.
- AI screening should support, not replace, human judgement: TA can **override** a "No Match" or manually evaluate unreadable CVs.
- Run tests: `dotnet test`.

## Production
See `docs/DEPLOYMENT_RUNBOOK.md` (configuration, release, backups, monitoring), `PRODUCTION_READINESS_AUDIT.md` (status and remaining work), `Dockerfile`, `docker-compose.staging.yml` and `.github/workflows/ci.yml`.
`schema-idempotent.sql` and `migration-after.sql` in the repository root are **outdated** snapshots: regenerate with `dotnet ef migrations script --idempotent` before using any SQL script.
