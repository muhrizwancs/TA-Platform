# System Maturity Audit Report

**System:** Talent Acquisition & Hiring Platform  
**Audit type:** Static source/configuration review plus safe restore/build/test execution  
**Audit date:** 2026-02-13  
**Scope:** Solution root, five projects, application source, Razor views, configuration, container definition, and existing tests  
**Change policy:** No application source, project file, configuration, database schema, migration, or package was changed by this audit.

## 1. Executive Summary

The solution is a functional ASP.NET Core MVC recruitment prototype with a coherent domain model and a visible 13-stage candidate journey. The strongest implementation areas are the centralized workflow transition helper, server-side candidate ownership checks for the main candidate actions, private-on-disk file location outside `wwwroot`, upload size/signature checks, and basic automated workflow tests.

It is not production-ready. The most serious confirmed risks are: (1) development/default credentials and a Docker SQL password are committed in repository configuration/documentation; (2) `UserManagementController.ToggleActive` and `ResetPassword` inherit only the controller-level `Users.View` permission rather than the stronger role-management permission, allowing any principal granted that permission to disable accounts or reset passwords; (3) most application controllers use hard-coded role authorization while dynamic permission assignments are enforced only in selected areas, creating an inconsistent authorization contract; and (4) production database initialization uses `EnsureCreated` and ad-hoc SQL table creation rather than migrations, creating schema evolution and deployment risks.

The active default ATS provider is a deterministic local keyword/skills matcher, not machine learning or an LLM. Claude is optional and selected only when `Ai:Provider=Anthropic` and an API key is present; failures silently fall back to the local matcher. Resume extraction supports text-bearing PDF and DOCX only; OCR is not implemented.

### Validation outcome

| Command | Result |
|---|---|
| `dotnet restore TalentAcquisition.slnx --disable-parallel` | Succeeded; 5 NU1902 moderate-vulnerability warnings |
| `dotnet build TalentAcquisition.slnx --no-restore` | Succeeded; 5 NU1902 warnings |
| `dotnet test TalentAcquisition.slnx --no-build --no-restore` | Succeeded: 12 passed, 0 failed, 0 skipped |
| Runtime against SQL Server, browser E2E, load test, backup/restore test | Not verified |

### Highest-impact limitations

1. Committed credentials/secrets in `appsettings.Development.json`, `appsettings.json` examples, and `docker-compose.yml`.
2. Insufficient authorization on account disable and password-reset actions.
3. Mixed hard-coded role checks and database permission checks; permission changes do not consistently govern all endpoints.
4. `EnsureCreated`/manual schema initialization with no EF migrations found.
5. No production-grade operational controls: email delivery, background processing, malware scanning, rate limiting, health checks, observability, backup/restore automation, or integration reliability patterns.

## 2. Architecture Overview

### Projects

- `src/TalentAcquisition.Core`: entities, enums, role constants, permissions, and pipeline presentation logic.
- `src/TalentAcquisition.Application`: contracts/records and options; this is a thin application boundary.
- `src/TalentAcquisition.Infrastructure`: EF Core `ApplicationDbContext`, services, initializer, local storage, resume extraction/evaluation.
- `src/TalentAcquisition.Web`: MVC controllers, authorization handler, view models, Razor views, CSS, startup/DI.
- `tests/TalentAcquisition.Tests`: xUnit tests using EF Core InMemory.

Project references are visible in `src/TalentAcquisition.Web/TalentAcquisition.Web.csproj:8-12` and the test project references Core/Application/Infrastructure at `tests/TalentAcquisition.Tests/TalentAcquisition.Tests.csproj:19-23`.

### Technology stack assessment

- .NET 10 / C# latest / nullable enabled: confirmed in `Directory.Build.props:1-7`.
- ASP.NET Core MVC and Identity with SQL Server: confirmed in `Program.cs:16-26` and project package references.
- EF Core InMemory is used by tests, not SQL Server: `TalentAcquisition.Tests.csproj:8-12` and `WorkflowTests.cs:25-26`.
- Bootstrap is loaded from a public CDN in `Views/Shared/_Layout.cshtml:25,52`; integrity pinning and self-hosted fallback were not found.
- The Docker SQL Server definition is development-oriented and uses a fixed password: `docker-compose.yml:5-14`.

## 3. Feature and Workflow Trace

The implemented journey is represented by `JobApplication.Status`, `ApplicationStatusHistory`, and `HiringWorkflowService.Allowed` (`HiringWorkflowService.cs:23-35`). Major paths are:

1. Job creation/publishing: `JobManagementController.Create/Edit/Publish` and `JobService.CreateAsync/UpdateAsync/SetStatusAsync`.
2. Candidate registration/application: `AccountController.Register` and `ApplicationsController.Apply`.
3. Resume upload: `SecureFileStorage.SaveResumeAsync`, then `ApplicationService.SubmitAsync`.
4. Resume evaluation: `ApplicationsController.Apply` calls `HiringWorkflowService.EvaluateResumeAsync` synchronously in the request (`ApplicationsController.cs:62-67`).
5. Quiz: `QuizManagementController` and `AssessmentController`; grading occurs server-side in `HiringWorkflowService.SubmitQuizAsync`.
6. Video: browser recording/upload in `Views/Assessment/Video.cshtml`, storage in `SecureFileStorage`, state transition in `SubmitVideoAsync`.
7. TA/video review: `WorkflowController.ReviewVideo/TaDecision`.
8. TA and hiring-department interviews: `WorkflowController.Schedule/Feedback`; service methods schedule and transition based on feedback.
9. Final approval/HR: `WorkflowController.ForwardToHr`, `HiringWorkflowService.ForwardToHrAsync`.
10. LMS access: an internal `LmsAccess` record and optional URL; no external LMS API client was found.
11. Offer: `OffersController` and `IssueOfferAsync`.
12. Acceptance/onboarding: `RespondToOfferAsync` adds the Employee role in `OffersController.Respond`.
13. Training: `TrainingService` and `LearningController`; completion is a database flag.

### Confirmed workflow strengths

- State transitions are centralized and reject targets not in `Allowed` (`HiringWorkflowService.cs:432-439`).
- Candidate application lookup uses candidate ownership for candidate-facing pages (`ApplicationService.GetAsync` contract and `ApplicationsController.Track:75-79`).
- Duplicate applications are prevented by a unique index on `(JobOpeningId, CandidateId)` (`ApplicationDbContext.cs:101-106`).
- Status history, notifications, and audit log objects are created for most service-driven transitions (`HiringWorkflowService.cs:438,441-458`).
- Offer expiry is checked server-side (`HiringWorkflowService.RespondToOfferAsync:398-400`).

### Confirmed workflow gaps

- No candidate withdrawal, reapplication policy, cancellation/reopen workflow, or explicit rejection-reason presentation model beyond status-history comments was found.
- `RejectAsync` can transition any state accepted by `Allowed` to `Rejected`, but there is no separate reason taxonomy or structured reason field (`HiringWorkflowService.cs:410-418`).
- Quiz attempts have no unique constraint per application/quiz and `StartQuizAsync`/`SubmitQuizAsync` behavior should be tested for repeat attempts and concurrent submissions; full runtime verification was not performed.
- The application, uploaded file, and immediate evaluation are not one database/file transaction. Cleanup is attempted in the controller only for some failures (`ApplicationsController.cs:45-67`).
- No scheduled process was found for expired offers, stale applications, retention cleanup, notification delivery, or abandoned uploads.
- External LMS integration is not implemented as an API integration. `ExternalLmsUrl` is only stored/displayed (`Options.cs:3-8`, `HiringWorkflowService.cs:357-360`, `LearningController.cs:18`).

## 4. Architecture and Code Quality Findings

### Findings

**F-001 — P0 — Account management authorization is too broad.**  `UserManagementController` has a class-level `HasPermission(AppPermissions.UsersView)` (`UserManagementController.cs:11-14`). `ToggleActive` and `ResetPassword` have only `[HttpPost]` (`:108-131`), not `UsersEdit`/`UsersAssignRoles`/a dedicated administrative policy. A user who receives only `Users.View` can therefore disable accounts or reset passwords. This is a confirmed privilege-escalation risk.

**F-002 — P1 — Authorization model is inconsistent.**  `Program.cs:60-65` registers dynamic permission policies, and `PermissionHandler.cs:19-42` queries role mappings. However, recruitment controllers use hard-coded role lists, for example `JobManagementController.cs:13-69`, `AssessmentController.cs:10-11`, `WorkflowController.cs:13-62`, and `OffersController.cs:19-67`. UI visibility uses permissions in `_Layout.cshtml:36-43`, while endpoint enforcement often uses roles. Permission changes can therefore hide navigation without consistently changing endpoint access, and role changes can leave authorization behavior inconsistent.

**F-003 — P1 — No EF migrations were found.**  `DatabaseInitializer.InitializeAsync` calls `db.Database.EnsureCreatedAsync` (`DatabaseInitializer.cs:13-22`) and manually creates permission tables using `ExecuteSqlRawAsync` (`:25-42`). This is unsuitable as a controlled production schema deployment strategy and can diverge from the EF model. No `Migrations` directory or migration files were found in the repository.

**F-004 — P2 — Controllers and views perform orchestration and authorization in multiple styles.**  The application boundary is thin; controllers call infrastructure services directly, and `HiringWorkflowService` owns a large set of unrelated resume, quiz, video, interview, approval, offer, notification, and audit concerns (`HiringWorkflowService.cs:14-466`). This is workable at current size but raises change coupling and test complexity.

**F-005 — P2 — Role listing has an N+1 query pattern.**  `AdminRolesController.Index` loads roles and permission mappings, then calls `FindAsync` and `GetUsersInRoleAsync` inside a loop (`AdminRolesController.cs:17-25`). This will become slow with many roles/users.

**F-006 — P2 — Cancellation-token propagation is generally good but not universal.**  Most EF/file calls accept `Ct`; however, `ApplicationController`/MVC actions and some helper operations do not expose or log cancellation/failure consistently. `SecureFileStorage.OpenReadAsync` and `DeleteAsync` ignore the supplied cancellation token (`SecureFileStorage.cs:50-60`).

## 5. Security Audit

### Authentication

- Password hashing is delegated to ASP.NET Core Identity; password length is set to 12 and lockout is enabled after five failures (`Program.cs:18-26`).
- Login uses `PasswordSignInAsync(... lockoutOnFailure: true)` and validates local return URLs (`AccountController.cs:14-34`).
- Cookie lifetime is eight hours with sliding expiration (`Program.cs:28-34`).
- Public registration immediately signs in the user and marks them as Candidate (`AccountController.cs:40-50`). Email confirmation, password reset by email, MFA, breached-password checks, concurrent-session policy, and account recovery were not implemented/found. Staff passwords are manually reset in the UI and displayed via flash text (`UserManagementController.cs:131-140`), which is a sensitive operational practice.

**F-007 — P0 — Credentials are committed/configured as defaults.**  `appsettings.Development.json:3-7` contains `SuperAdmin-ChangeMe-2026!` and `DemoOnly-ChangeMe-2026!`. `appsettings.json:3` contains a local connection string and `:25-27` contains a default super-admin email/blank password. `docker-compose.yml:9` contains `Your_strong_Passw0rd!`, also reproduced in `README.md:28`. Even if intended for development, repository exposure and accidental environment reuse create account/database takeover risk. Rotate any exposed real values and use secret stores/environment injection.

**F-008 — P1 — Email verification and MFA are absent.**  Registration sets no confirmation flow and immediately signs in (`AccountController.cs:40-50`); the initializer creates the super admin with `EmailConfirmed=true` (`DatabaseInitializer.cs:95-103`). No MFA setup/challenge or recovery flow was found. This is a production account-assurance gap, not a claim that password hashing is vulnerable.

**F-009 — P1 — No application rate limiting or brute-force controls beyond Identity lockout.**  `Program.cs` configures Identity lockout but no ASP.NET Core rate limiter, reverse-proxy policy, upload throttling, or per-IP controls were found. Login, registration, resume/video upload, and AI-triggering application submission are exposed to abuse.

### Authorization and IDOR

- Candidate ownership is checked for candidate application tracking, quiz, video, offer response, and offer letter paths.
- Staff details/files use `CanViewAsync` and department scope (`AppController.cs:18-35`, `ApplicationsController.cs:95-121`).
- The department scope is based on a mutable free-text `ApplicationUser.Department` and case-insensitive string comparison; department referential integrity and rename handling were not found.
- Super Admin bypasses dynamic permission checks in `PermissionHandler.cs:21-26`; this is intentional but should be protected by strong operational controls.

**F-010 — P1 — Dynamic permission changes do not govern role-authorized endpoints.**  Confirmed by the mixed annotations cited in F-002. A permission administrator may believe access was revoked based on the database mapping/UI, while `[Authorize(Roles=...)]` endpoints remain governed by role membership. Conversely, adding a permission does not grant access to endpoints that still require a role.

**F-011 — P1 — Role/account changes are incompletely audited.**  Role changes log an informational message only (`AdminRolesController.cs:57`); user role edits and resets do not create `AuditLog` records (`UserManagementController.cs:39-56,131-140`). Security-sensitive administrative actions therefore lack the same durable audit trail as workflow actions.

### Web security and data exposure

- Global MVC antiforgery validation is registered (`Program.cs:59`), and the video JavaScript explicitly sends a token (`Views/Assessment/Video.cshtml:40,128-132`).
- Razor output is normally encoded; no `Html.Raw` use was found in the searched views. The video page uses `textContent` for response messages (`Video.cshtml:53`), reducing that specific XSS risk.
- Login return URL is protected with `Url.IsLocalUrl` (`AccountController.cs:23`).
- No custom security headers, CSP, Permissions-Policy, Referrer-Policy, or explicit production cookie `Secure`/`SameSite` policy was found. HSTS/HTTPS are only enabled outside Development (`Program.cs:83-88`).
- File storage is outside `wwwroot`, randomizes names, checks extensions and magic headers, and constrains resolved paths (`SecureFileStorage.cs:11-15,17-28,34-47,81-87`). It does not scan for malware, inspect full archive structure, validate DOCX/PDF parsing safety beyond headers, or provide retention/deletion controls.
- Resume text can be sent to Anthropic when configured (`ResumeEvaluators.cs:97-147`). Consent, DPA/data residency, redaction, retention, provider audit, and opt-out policy were not found.

**F-012 — P1 — Sensitive candidate documents have no malware scanning or retention policy.**  Confirmed by `SecureFileStorage` having only extension/header/size checks and no scanner/quarantine/cleanup component. Resumes and videos are PII and potentially active-content containers. Local disk also lacks demonstrated backup, replication, or lifecycle controls.

## 6. Database and Data Integrity Audit

### Strengths

- Unique application key `(JobOpeningId, CandidateId)` and unique resume/evaluation/offer/LMS relationships are configured (`ApplicationDbContext.cs:101-106,121-134,187-200`).
- Important string lengths and decimal precision are configured (`ApplicationDbContext.cs:89-99,129-140`).
- Several lookup indexes exist for status, publication, history, notifications, and progress (`ApplicationDbContext.cs:98,111,157,221`).
- Restrictive deletes protect several historical relationships.

### Risks and limitations

**F-013 — P1 — Workflow writes are not transactionally isolated from concurrent requests.**  Each service operation loads an application, validates status, mutates related entities, and calls `SaveChangesAsync`; no explicit transaction or concurrency token is configured in `Entities.cs`/`ApplicationDbContext.cs`. Two concurrent reviewers can both pass a status check and create competing feedback/transition records. SQL unique constraints mitigate some duplicates but do not serialize state transitions.

**F-014 — P1 — Production data initialization is not migration/backup/recovery ready.**  See F-003. `EnsureCreated` and startup seeding also make startup dependent on database DDL permissions and can fail the application (`Program.cs:69-80`). Backup/restore policy is not represented in source and was not verified.

**F-015 — P2 — Large result sets are not consistently paginated.**  `JobService.SearchPublishedAsync` and `SearchAllAsync` return complete lists (`JobAndApplicationServices.cs:10-67`); application search returns a list and staff dashboards take only after retrieval (`ApplicationsController.cs:83-91`, `DashboardControllers.cs:18`). User management caps at 200 but has no paging (`UserManagementController.cs:15-25`). This is not suitable without additional controls for tens of thousands of records.

**F-016 — P2 — Dashboard and history queries can scan broad tables.**  `DashboardService.GetSummaryAsync` groups applications and loads all status history (`SupportServices.cs:98-124`), and job search counts applications per row (`JobAndApplicationServices.cs:35-46`). These may be acceptable at small scale but need measured query plans, covering indexes, pre-aggregation or caching at larger scale.

**F-017 — P2 — Data lifecycle and deletion semantics are incomplete.**  Candidate PII, resumes, videos, notes, audit logs, notifications, and training history have no documented retention, export, erasure, legal hold, or anonymization workflow. Cascade/restrict choices exist but organizational deletion requirements were not verified.

## 7. ATS and Resume Screening Audit

### Actual implementation

- `ResumeTextExtractor` supports PDF via PdfPig and DOCX via ZIP/XML (`ResumeTextExtractor.cs:9-47`). OCR is not present; scanned/image resumes return empty text or fail extraction and are routed to manual review (`HiringWorkflowService.cs:52-82`).
- `KeywordResumeEvaluator` is a deterministic rule-based matcher (`ResumeEvaluators.cs:10-95`). Its score is 70% required skill credit, 20% job keyword coverage, and 10% regex-detected maximum years (`:30-60`). It uses whole-term matching and partial multi-word credit (`:63-85`). This is not machine learning or genuine AI.
- `ClaudeResumeEvaluator` is an optional external LLM adapter (`ResumeEvaluators.cs:97-154`). `ResumeEvaluatorSelector` activates it only for `Ai:Provider=Anthropic` with a nonblank key, otherwise uses local matching (`:156-169`). Default configuration is `Local` (`appsettings.json:18-22`).
- Any non-cancellation Claude exception silently falls back to local scoring (`ResumeEvaluators.cs:163-168`). The result stores provider name, summary, matched/missing JSON, and score.

**F-018 — P1 — ATS scoring is brittle and can create unfair false negatives/positives.**  Evidence: exact whole-term matching, comma-separated skills, keyword extraction, and regex-only experience parsing (`ResumeEvaluators.cs:28-60,72-93`). Synonyms, abbreviations, context, dates, seniority, non-English resumes, tables, columns, formatting, and equivalent skills are not robustly handled. Candidates can be rejected at `MinMatchScore` (`HiringWorkflowService.cs:85-106`) based on extraction and terminology rather than qualification.

**F-019 — P2 — AI fallback can change scoring semantics without a prominent decision record.**  The fallback stores a provider string, but there is no retry/circuit-breaker/operational alert and no policy requiring manual review for provider changes (`ResumeEvaluators.cs:156-169`). A transient external failure can therefore produce a materially different local score.

**F-020 — P2 — Resume evaluation runs synchronously during application submission.**  `ApplicationsController.Apply` uploads, persists, and immediately evaluates in the request (`ApplicationsController.cs:45-69`). PDF parsing and a 60-second external AI call (`Program.cs:52`) can hold request resources, produce poor user experience, and amplify load under concurrent submissions. No durable job/outbox/worker is present.

## 8. Frontend and UX Audit

### Positive evidence

- Shared layout provides navigation, flash messages, responsive viewport, and role/permission-aware links (`Views/Shared/_Layout.cshtml:19-54`).
- Candidate quiz/video pages include browser-side validation and server-side validation remains authoritative.
- Razor encoding is the default and no `Html.Raw` was found in the searched views.

### Gaps

- Bootstrap and scripts are CDN dependencies without SRI pinning (`_Layout.cshtml:25,52`); offline/blocked CDN behavior was not verified.
- No automated accessibility, browser, or end-to-end tests exist in the test project. Keyboard/screen-reader behavior, focus handling, mobile video behavior, and error/loading states are therefore not verified.
- Staff application search and job lists lack general server-side pagination; empty states and long-list usability should be verified from views.
- Candidate-facing email/SMS notifications are represented only as in-app database notifications; no delivery channel is implemented.
- Dashboard accuracy under concurrent state changes was not runtime verified.

## 9. Performance and Scalability Assessment

No benchmark or load test was run; all capacity statements below are static estimates, not measurements.

- **100 concurrent users:** Basic MVC/EF operations may work on a suitable SQL Server host, but synchronous resume parsing/AI, large uploads, and per-request layout notification counts can create request and connection pressure. Actual behavior is **Not verified**.
- **1,000 candidates:** Non-paginated job/application searches and dashboard history scans may become noticeable; local disk and synchronous extraction are operational risks.
- **10,000 candidates / 50,000 applications:** Full-list queries, application counts, history scans, local file storage, and no background processing/queue are not a demonstrated scalable design. Database plans, memory, throughput, and storage growth are **Not measured**.

**F-021 — P1 — No background processing, retry, circuit breaker, or external-service reliability layer.**  The only external HTTP call is the Claude client with a 60-second timeout (`Program.cs:52`; `ResumeEvaluators.cs:132`). There is no bounded retry, circuit breaker, queue, idempotency key, or operational alert. The LMS has no external client, and notifications are database inserts only.

**F-022 — P2 — Local filesystem storage is a single-node production bottleneck.**  `SecureFileStorage` writes under `App_Data/Uploads` (`appsettings.json:8-12`, `SecureFileStorage.cs:63-70`). There is no object-storage abstraction beyond the current local implementation, replication, quota monitoring, or cleanup. It is acceptable for development/single-node demonstrations but not a proven multi-instance design.

## 10. Testing and QA Audit

The test project contains 12 tests: workflow tests in `WorkflowTests.cs` and three permission-shape tests in `PermissionTests.cs`. The executed suite passed 12/12.

Covered scenarios include matching/nonmatching/unreadable CV, quiz pass/fail behavior, video length enforcement, and permission-code invariants (`WorkflowTests.cs:64-178`, `PermissionTests.cs:7-32`).

Not covered by existing tests:

- MVC controller authorization and direct URL access.
- Dynamic `PermissionHandler` behavior and permission revocation.
- `ToggleActive`/`ResetPassword` authorization (critical).
- CSRF, open redirect, cookie/security-header behavior.
- SQL Server integration, migrations, initializer idempotency, and real cascade behavior.
- File signature, traversal, oversized upload, malformed archive/PDF, cleanup failure, and malware scanning.
- Duplicate/concurrent application, quiz attempt, feedback, and state-transition races.
- Department isolation and staff access to resumes/videos.
- ATS edge cases, synonyms, OCR/scanned CVs, provider fallback, malformed Claude responses, and fairness/regression fixtures.
- Browser/mobile/accessibility and end-to-end workflow.
- Performance/load, backup/restore, health checks, and external integration failure.

**F-023 — P2 — Test coverage is narrow and uses EF InMemory only.**  Passing tests prove the tested service cases pass under InMemory; they do not prove SQL Server translation, authorization filters, HTTP behavior, file-system behavior, or production startup. Coverage percentage was not collected.

## 11. Production Readiness and DevOps

Confirmed present: non-development exception handler/HSTS/HTTPS redirect (`Program.cs:83-88`), user secrets ID in the web project (`TalentAcquisition.Web.csproj:5`), basic logging configuration, and Docker SQL Server development support.

Not found or not verified: health checks/readiness endpoints, structured centralized logging sink, metrics/tracing, alerting, CI/CD definition, containerized web deployment, graceful shutdown strategy, key-ring persistence for multi-instance cookies, production secret rotation, database migration pipeline, backup/restore runbook, malware scanning, retention policy, WAF/rate limit, and resilience tests.

**F-024 — P1 — Startup auto-initialization is a deployment and availability risk.**  `Program.cs:69-80` performs DDL/seeding on application startup and rethrows failures. This couples web startup to SQL availability/DDL permission and can cause all instances to race during deployment. It also makes production schema changes opaque.

**F-025 — P2 — Monitoring and operational diagnostics are insufficient.**  Logging is primarily application logs and informational role messages; no health, metrics, tracing, AI cost/latency telemetry, queue depth, file-storage capacity, or security-event dashboard was found.

## 12. External Integrations and Reliability

- Claude integration exists but is opt-in and active only under explicit configuration. It sends up to 20,000 characters of resume text to Anthropic and has a 60-second client timeout (`ResumeEvaluators.cs:106-132`). API key is read from configuration, but secret storage/rotation is an operational concern.
- LMS integration is not an API integration. `ExternalLmsUrl` is an optional link stored in `LmsAccess`; no authentication, enrollment call, callback, sync, timeout, retry, or failure state exists.
- Email/SMS/push delivery is not implemented. Notifications are rows in SQL Server and are displayed in the web application.
- No background worker or hosted service was found.

## 13. Maturity Scorecard

Scores are audit assessments, not certifications.

| Area | Score | Level | Rationale |
|---|---:|---|---|
| Architecture | 57 | Developing | Clear Core/Application/Infrastructure/Web split, but thin application layer and large workflow service. |
| Code quality | 59 | Developing | Readable modern C#, async EF use, and validation; duplication, broad services, and mixed authorization remain. |
| Security | 38 | Basic | Good CSRF/local redirect/file path basics, offset by committed credentials, weak admin endpoint authorization, absent MFA/rate limits/scanning/headers. |
| Authentication & authorization | 42 | Developing | Identity lockout/password hashing and candidate ownership exist, but email verification/MFA and consistent permission enforcement are missing. |
| Database design | 58 | Developing | Useful constraints/indexes and precision; no migrations, concurrency strategy, retention, or proven SQL Server integration tests. |
| ATS/resume evaluation | 45 | Developing | Explainable local score and optional LLM adapter, but brittle extraction/matching and fairness/provider governance gaps. |
| Recruitment workflow | 65 | Mature | Broad 13-step model and centralized transitions exist; withdrawal, cancellation, concurrency, reminders, and structured decisions are incomplete. |
| User experience | 55 | Developing | Functional MVC pages and responsive shell; no browser/accessibility evidence, email, robust loading states, or scalable list UX. |
| Performance | 43 | Developing | Async basics and some indexes, but synchronous evaluation, non-paginated lists, broad dashboards, and no caching/queue. |
| Testing | 34 | Basic | 12 passing unit/service tests, but no controller, integration, security, browser, load, or SQL Server tests. |
| Scalability | 35 | Basic | Single-node local files, synchronous work, full-list queries, no worker/object storage/observability. |
| Production readiness | 31 | Basic | HTTPS/error handler and basic config exist; deployment, migrations, secrets, backup, monitoring, and reliability controls are incomplete. |
| Monitoring & maintainability | 37 | Basic | Some logs/audit rows and centralized workflow; no metrics/tracing/health/retention and high coupling. |

**Overall maturity score: 46/100 — Developing.** This reflects a credible functional academic/prototype foundation, not readiness for real organizational hiring data.

## 14. Prioritized Improvement Roadmap

The structured version is also in `SYSTEM_MATURITY_FINDINGS.csv`.

### P0 — Critical

1. **F-001:** Restrict account disable/reset operations to a dedicated administrative policy and add authorization tests.
2. **F-007:** Remove committed/default credentials, rotate exposed values, use secret management, and fail closed for unsafe defaults.

### P1 — High

3. **F-002/F-010:** Establish one server-side authorization model and audit every endpoint; do not rely on UI visibility.
4. **F-003/F-014/F-024:** Introduce versioned EF migrations and an external deployment migration process; remove production `EnsureCreated`/ad-hoc DDL.
5. **F-013:** Add optimistic concurrency/state-transition protection and transaction boundaries for workflow writes.
6. **F-012:** Add malware scanning/quarantine, retention/deletion policy, private object storage, and access logging for documents/videos.
7. **F-018:** Treat ATS output as decision support; add extraction/OCR strategy, synonym/context matching, calibrated thresholds, explanation, manual review, fairness evaluation, and candidate appeal/override governance.
8. **F-020/F-021:** Move evaluation and other long work to an idempotent background queue with bounded retries, timeout policy, dead-letter handling, and operator visibility.
9. **F-008/F-009:** Add email verification, MFA for staff, recovery flows, rate limiting, and stronger session/security-cookie controls.
10. **F-011:** Create immutable security audit events for role, permission, password, lockout, and account changes.

### P2 — Medium

11. **F-015/F-016:** Add stable keyset/page pagination, projections, query-plan review, and dashboard aggregation/caching.
12. **F-022:** Abstract object storage and add lifecycle/replication/quota monitoring.
13. **F-023:** Add SQL Server integration tests, authorization/controller tests, file security tests, workflow race tests, and coverage reporting.
14. **F-025:** Add structured logs, metrics, tracing, health/readiness endpoints, and alerts.
15. Improve rejection taxonomy, withdrawal/reapplication, reminders, expiry jobs, and data retention/export/anonymization.
16. Add browser E2E, accessibility, responsive/mobile, error/loading/empty-state coverage.

### P3 — Low

17. Pin CDN resources with SRI or self-host assets; improve CSP and other headers.
18. Split `HiringWorkflowService` by bounded concern while preserving the existing workflow contract.
19. Add richer search/filtering, saved queues, calendar integration, and reporting after security/reliability work.

## 15. Recommended Implementation Phases

### Phase 0 — Containment

Rotate all exposed credentials; remove secrets from tracked configuration; restrict F-001 account actions; inventory all users/roles; enable staff MFA/rate limits; preserve and review security logs.

### Phase 1 — Data and authorization foundation

Adopt one permission/policy model, add authorization integration tests, introduce migrations and deployment ownership, add concurrency tokens/transactions, and define retention/deletion rules.

### Phase 2 — Secure document and ATS platform

Add malware scanning/quarantine, object storage, private signed/authorized access, upload lifecycle, OCR/extraction quality, explainable calibrated scoring, human review and fairness test datasets.

### Phase 3 — Reliable workflow operations

Add a durable background queue/outbox, evaluation jobs, notification email delivery, offer/expiry reminders, idempotency, retries/circuit breakers, and external LMS integration only if its API/security contract is defined.

### Phase 4 — Scale, observability, and UX

Paginate/project queries, optimize SQL plans, add caching where measured, add metrics/tracing/health checks/alerts, browser E2E/accessibility tests, and production deployment/backup drills.

## 16. Verification Plan for Next Phase

- Add negative authorization tests for every controller action, especially direct URL and changed-permission cases.
- Run SQL Server integration tests against a disposable non-production database and validate migration idempotency.
- Test two concurrent requests against the same application at every transition.
- Upload malformed, oversized, polyglot, password-protected, scanned, and maliciously instrumented files in a quarantined test environment.
- Build ATS regression fixtures covering synonyms, abbreviations, tables, multiple languages, dates, formatting, and protected characteristics exclusion.
- Run browser E2E through the full journey for candidate, TA, management, hiring department, HR, and unauthorized users.
- Execute measured load tests at 100 concurrent users and representative 1,000/10,000/50,000-record datasets; record p95 latency, errors, memory, SQL duration, queue depth, and storage throughput.
- Perform restore drills and verify audit/log retention, incident response, and secret rotation.

## 17. Final Conclusion

The platform has a solid functional demonstration base: its domain model covers the requested hiring journey, the workflow service centralizes transitions, the file layer avoids direct static exposure, and the existing service tests pass. The implementation should be described as a developing prototype rather than a production hiring system.

Before real organizational use, address the P0 findings immediately, standardize authorization, move schema management to migrations, add concurrency and operational controls, protect and lifecycle candidate documents, and validate ATS fairness and reliability. Build/test success is necessary but does not reduce the confirmed security, deployment, privacy, and scalability gaps above.

---

## Appendix A — Evidence Index

| Evidence | Location |
|---|---|
| DI, Identity, cookie, upload limits, antiforgery, policies, startup | `src/TalentAcquisition.Web/Program.cs:11-97` |
| Development credentials/default config | `src/TalentAcquisition.Web/appsettings.Development.json:1-9`; `src/TalentAcquisition.Web/appsettings.json:1-41` |
| Docker credential | `docker-compose.yml:5-14` |
| EF model/indexes/relationships | `src/TalentAcquisition.Infrastructure/ApplicationDbContext.cs:51-232` |
| Startup schema/seed | `src/TalentAcquisition.Infrastructure/DatabaseInitializer.cs:10-202` |
| Workflow state machine | `src/TalentAcquisition.Infrastructure/HiringWorkflowService.cs:23-35,432-458` |
| ATS local/Claude selector | `src/TalentAcquisition.Infrastructure/ResumeEvaluators.cs:10-169` |
| Extraction | `src/TalentAcquisition.Infrastructure/ResumeTextExtractor.cs:9-47` |
| File validation/storage | `src/TalentAcquisition.Infrastructure/SecureFileStorage.cs:8-87` |
| Permission handler | `src/TalentAcquisition.Web/Authorization/PermissionAuthorization.cs:9-50` |
| Account admin actions | `src/TalentAcquisition.Web/Controllers/UserManagementController.cs:11-150` |
| Candidate/staff file access | `src/TalentAcquisition.Web/Controllers/ApplicationsController.cs:18-121` |
| Existing tests | `tests/TalentAcquisition.Tests/WorkflowTests.cs:10-178`; `PermissionTests.cs:5-32` |
| Validation output | Restore/build/test executed on 2026-02-13; see Executive Summary |
