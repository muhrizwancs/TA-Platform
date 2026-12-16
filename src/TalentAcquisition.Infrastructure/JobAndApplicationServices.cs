
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

public sealed class JobService(ApplicationDbContext db) : IJobService
{
    public async Task<IReadOnlyList<JobListItem>> SearchPublishedAsync(
        JobSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var query = db.JobOpenings
            .AsNoTracking()
            .Where(x => x.Status == JobStatus.Published &&
                        (x.ClosingUtc == null || x.ClosingUtc >= now));

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = query.Where(x =>
                x.Title.Contains(request.Search) ||
                x.Description.Contains(request.Search));

        if (!string.IsNullOrWhiteSpace(request.Department))
            query = query.Where(x => x.Department == request.Department);

        if (!string.IsNullOrWhiteSpace(request.Location))
            query = query.Where(x => x.Location == request.Location);

        if (!string.IsNullOrWhiteSpace(request.EmploymentType))
            query = query.Where(x => x.EmploymentType == request.EmploymentType);

        return await query
            .OrderByDescending(x => x.PublishedUtc)
            .Select(x => new JobListItem(
                x.Id,
                x.Title,
                x.Department,
                x.Location,
                x.EmploymentType,
                x.VacancyCount,
                x.ClosingUtc,
                x.Applications.Count))
            .ToListAsync(cancellationToken);
    }

    public Task<IReadOnlyList<JobOpening>> SearchActiveAsync(string? search, CancellationToken cancellationToken = default)
        => SearchByLifecycleAsync(search, active: true, cancellationToken);

    public Task<IReadOnlyList<JobOpening>> SearchHistoryAsync(string? search, CancellationToken cancellationToken = default)
        => SearchByLifecycleAsync(search, active: false, cancellationToken);

    private async Task<IReadOnlyList<JobOpening>> SearchByLifecycleAsync(string? search, bool active, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var query = db.JobOpenings
            .Include(x => x.Applications)
            .Include(x => x.Quizzes).ThenInclude(q => q.Questions)
            .AsNoTracking().AsSplitQuery();

        query = active
            ? query.Where(x => x.Status == JobStatus.Draft || (x.Status == JobStatus.Published && (x.ClosingUtc == null || x.ClosingUtc >= now)))
            : query.Where(x => (x.Status != JobStatus.Published && x.Status != JobStatus.Draft) || (x.Status == JobStatus.Published && x.ClosingUtc != null && x.ClosingUtc < now));

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => x.Title.Contains(search) || x.Department.Contains(search));

        return await query.OrderByDescending(x => x.UpdatedUtc ?? x.CreatedUtc).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<JobOpening>> SearchAllAsync(
        string? search,
        CancellationToken cancellationToken = default)
    {
        var query = db.JobOpenings
            .Include(x => x.Applications)
            .Include(x => x.Quizzes)
                .ThenInclude(q => q.Questions)
            .AsNoTracking()
            .AsSplitQuery();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x =>
                x.Title.Contains(search) ||
                x.Department.Contains(search));

        return await query
            .OrderByDescending(x => x.CreatedUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<JobOpening?> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => db.JobOpenings
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    /// <summary>
    /// The job with its assigned quizzes (and their questions), in assignment order. The quizzes are loaded with an explicit
    /// query so the result never depends on how a many-to-many include is fixed up on an untracked graph.
    /// </summary>
    public async Task<JobOpening?> GetForWorkflowAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var job = await db.JobOpenings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (job is null) return null;
        var assigned = await db.JobQuizAssignments.AsNoTracking()
            .Where(a => a.JobOpeningId == id)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.CreatedUtc)
            .Select(a => a.QuizId)
            .ToListAsync(cancellationToken);
        var quizzes = await db.Quizzes.AsNoTracking().Include(q => q.Questions).Where(q => assigned.Contains(q.Id)).ToListAsync(cancellationToken);
        job.Quizzes = assigned.Select(qid => quizzes.FirstOrDefault(q => q.Id == qid)).Where(q => q is not null).Select(q => q!).ToList();
        return job;
    }

    public async Task<JobOpening> CreateAsync(
        JobOpening job,
        CancellationToken cancellationToken = default)
    {
        job.Status = JobStatus.Draft;

        db.JobOpenings.Add(job);

        await db.SaveChangesAsync(cancellationToken);

        return job;
    }

    public async Task UpdateAsync(
        JobOpening job,
        CancellationToken cancellationToken = default)
    {
        var existing = await db.JobOpenings
            .SingleOrDefaultAsync(x => x.Id == job.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Job not found.");

        // Reject the save when the job changed after the edit form was opened (the form carries the version it was based on).
        if (job.RowVersion is { Length: > 0 }) db.Entry(existing).Property(x => x.RowVersion).OriginalValue = job.RowVersion;

        existing.UseAiScoring = job.UseAiScoring;
        existing.Title = job.Title;
        existing.Department = job.Department;
        existing.Description = job.Description;
        existing.Responsibilities = job.Responsibilities;
        existing.EligibilityCriteria = job.EligibilityCriteria;
        existing.RequiredSkills = job.RequiredSkills;
        existing.EmploymentType = job.EmploymentType;
        existing.Location = job.Location;
        existing.VacancyCount = job.VacancyCount;
        existing.ClosingUtc = job.ClosingUtc;
        existing.MinMatchScore = job.MinMatchScore;
        existing.VideoPrompt = job.VideoPrompt;
        existing.UpdatedUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateVideoPromptAsync(
        Guid id,
        string prompt,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(prompt))
            throw new InvalidOperationException("The video instruction cannot be empty.");

        var job = await db.JobOpenings
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException("Job not found.");

        job.VideoPrompt = prompt.Trim();
        job.UpdatedUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
    }

    public Task PublishAsync(Guid id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, JobStatus.Published, cancellationToken);

    public Task UnpublishAsync(Guid id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, JobStatus.Draft, cancellationToken);

    public Task CloseAsync(Guid id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, JobStatus.Closed, cancellationToken);

    public Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, JobStatus.Archived, cancellationToken);

    public Task ReactivateAsync(Guid id, CancellationToken cancellationToken = default)
        => SetStatusAsync(id, JobStatus.Published, cancellationToken);

    public async Task AssignQuizAsync(Guid jobId, Guid quizId, CancellationToken cancellationToken = default)
    {
        if (!await db.JobOpenings.AnyAsync(x => x.Id == jobId, cancellationToken)) throw new KeyNotFoundException("Job not found.");
        if (await db.JobQuizAssignments.AnyAsync(a => a.JobOpeningId == jobId && a.QuizId == quizId, cancellationToken)) return;   // no duplicate assignments
        await EnsureAssignableAsync([quizId], cancellationToken);
        var next = (await db.JobQuizAssignments.Where(a => a.JobOpeningId == jobId).MaxAsync(a => (int?)a.SortOrder, cancellationToken) ?? 0) + 1;
        db.JobQuizAssignments.Add(new JobQuizAssignment { JobOpeningId = jobId, QuizId = quizId, SortOrder = next });
        await TouchJobAsync(jobId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnassignQuizAsync(Guid jobId, Guid quizId, CancellationToken cancellationToken = default)
        => await SetQuizAssignmentsAsync(jobId, (await db.JobQuizAssignments.Where(a => a.JobOpeningId == jobId && a.QuizId != quizId).Select(a => a.QuizId).ToListAsync(cancellationToken)), cancellationToken);

    public async Task SetQuizAssignmentsAsync(Guid jobId, IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default)
    {
        if (!await db.JobOpenings.AnyAsync(x => x.Id == jobId, cancellationToken)) throw new KeyNotFoundException("Job not found.");
        var wanted = quizIds.Where(x => x != Guid.Empty).Distinct().ToList();
        // Assignments of archived (removed) quizzes are invisible to the user and stay untouched as history.
        var current = await db.JobQuizAssignments.Where(a => a.JobOpeningId == jobId && !a.Quiz.IsArchived).ToListAsync(cancellationToken);
        var currentIds = current.Select(a => a.QuizId).ToHashSet();

        var toAdd = wanted.Where(id => !currentIds.Contains(id)).ToList();
        var toRemove = current.Where(a => !wanted.Contains(a.QuizId)).ToList();
        if (toAdd.Count == 0 && toRemove.Count == 0) return;

        await EnsureAssignableAsync(toAdd, cancellationToken);
        foreach (var assignment in toRemove)
        {
            if (await db.QuizAttempts.AnyAsync(a => a.QuizId == assignment.QuizId && a.JobApplication.JobOpeningId == jobId, cancellationToken))
                throw new InvalidOperationException("A quiz that candidates have already attempted for this job cannot be removed; its results are preserved.");
            db.JobQuizAssignments.Remove(assignment);
            // A quiz that was originally owned by this job is released so it no longer silently applies to it.
            var quiz = await db.Quizzes.SingleOrDefaultAsync(q => q.Id == assignment.QuizId && q.JobOpeningId == jobId, cancellationToken);
            if (quiz is not null) { quiz.JobOpeningId = null; quiz.UpdatedUtc = DateTime.UtcNow; }
        }
        var next = current.Count == 0 ? 0 : current.Max(a => a.SortOrder);
        foreach (var id in toAdd) db.JobQuizAssignments.Add(new JobQuizAssignment { JobOpeningId = jobId, QuizId = id, SortOrder = ++next });
        await TouchJobAsync(jobId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Only Published quizzes (active, not archived, with usable questions) can be newly assigned. Drafts never can.</summary>
    private async Task EnsureAssignableAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken)
    {
        if (quizIds.Count == 0) return;
        var found = await db.Quizzes.AsNoTracking().Where(q => quizIds.Contains(q.Id))
            .Select(q => new { q.Id, q.Title, q.IsActive, q.IsArchived, Usable = q.Questions.Count(x => x.IsActive && x.IsApproved) })
            .ToListAsync(cancellationToken);
        if (found.Count != quizIds.Distinct().Count()) throw new KeyNotFoundException("Quiz not found.");
        var bad = found.Where(q => q.IsArchived || !q.IsActive || q.Usable == 0).Select(q => q.Title).ToList();
        if (bad.Count > 0) throw new InvalidOperationException($"Only published quizzes can be assigned to a job. Not published: {string.Join(", ", bad)}.");
    }

    private async Task TouchJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await db.JobOpenings.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is not null) job.UpdatedUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// A job must not go live while one of its assigned quizzes is still a draft: candidates would silently skip the assessment.
    /// Archived (removed) quizzes are ignored - they are never offered to candidates and no longer appear anywhere - and the
    /// message names every offending quiz with its exact reason so the fix is obvious.
    /// </summary>
    private async Task EnsureQuizzesReadyAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var rows = await db.JobQuizAssignments.AsNoTracking()
            .Where(a => a.JobOpeningId == jobId && !a.Quiz.IsArchived)
            .Select(a => new { a.Quiz.Title, a.Quiz.IsActive, Usable = a.Quiz.Questions.Count(x => x.IsActive && x.IsApproved) })
            .ToListAsync(cancellationToken);
        var notReady = rows.Where(q => !q.IsActive || q.Usable == 0)
            .Select(q => !q.IsActive ? $"\"{q.Title}\" (draft - publish it in Quizzes)" : $"\"{q.Title}\" (no active, approved questions)")
            .ToList();
        if (notReady.Count > 0)
            throw new InvalidOperationException($"These assigned quizzes are not published: {string.Join(", ", notReady)}. Publish them, or remove them from the job, before publishing the job.");
    }

    private async Task SetStatusAsync(
        Guid id,
        JobStatus status,
        CancellationToken cancellationToken)
    {
        var job = await db.JobOpenings
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException("Job not found.");

        if (status == JobStatus.Published) await EnsureQuizzesReadyAsync(id, cancellationToken);

        job.Status = status;

        if (status == JobStatus.Published && job.PublishedUtc is null)
            job.PublishedUtc = DateTime.UtcNow;

        job.UpdatedUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class ApplicationService(ApplicationDbContext db) : IApplicationService
{
    public async Task<IReadOnlyList<ApplicationListItem>> GetForCandidateAsync(
        Guid candidateId,
        CancellationToken cancellationToken = default)
    {
        var source = db.JobApplications
            .Where(x => x.CandidateId == candidateId)
            .OrderByDescending(x => x.AppliedUtc);

        return await Query(source)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ApplicationListItem>> SearchAsync(
        Guid? jobId,
        IReadOnlyCollection<ApplicationStatus>? statuses,
        string? search,
        string? departmentScope,
        CancellationToken cancellationToken = default)
    {
        IQueryable<JobApplication> source = db.JobApplications
            .AsNoTracking();

        // Job filter
        if (jobId.HasValue)
            source = source.Where(x => x.JobOpeningId == jobId.Value);

        // Status filter
        if (statuses is { Count: > 0 })
        {
            var statusList = statuses.ToList();
            source = source.Where(x => statusList.Contains(x.Status));
        }

        // Department authorization scope
        if (!string.IsNullOrWhiteSpace(departmentScope))
            source = source.Where(x =>
                x.JobOpening.Department == departmentScope);

        // Candidate and job search
        if (!string.IsNullOrWhiteSpace(search))
        {
            source = source.Where(x =>
                x.Candidate.DisplayName.Contains(search) ||
                x.Candidate.Email!.Contains(search) ||
                x.JobOpening.Title.Contains(search));
        }

        // IMPORTANT:
        // Apply ordering and limit BEFORE projecting into ApplicationListItem.
        var orderedSource = source
            .OrderByDescending(x => x.AppliedUtc)
            .Take(500);

        return await Query(orderedSource)
            .ToListAsync(cancellationToken);
    }

    public Task<JobOpening?> GetJobAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => db.JobOpenings
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<JobApplication?> GetAsync(
        Guid id,
        Guid? candidateId = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.JobApplications
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.JobOpening)
            .Include(x => x.Candidate)
            .Include(x => x.StatusHistory)
                .ThenInclude(h => h.ChangedBy)
            .Include(x => x.Notes)
                .ThenInclude(n => n.Author)
            .Include(x => x.Resume)
                .ThenInclude(r => r!.Evaluation)
            .Include(x => x.QuizAttempts)
                .ThenInclude(a => a.Quiz)
            .Include(x => x.VideoSubmissions)
                .ThenInclude(v => v.Reviews)
                    .ThenInclude(r => r.Reviewer)
            .Include(x => x.Interviews)
                .ThenInclude(i => i.Feedback)
                    .ThenInclude(f => f.Reviewer)
            .Include(x => x.Interviews)
                .ThenInclude(i => i.ScheduledBy)
            .Include(x => x.HiringApprovals)
                .ThenInclude(a => a.Approver)
            .Include(x => x.Offer)
                .ThenInclude(o => o!.IssuedBy)
            .Include(x => x.LmsAccess)
            .Where(x => x.Id == id);

        if (candidateId.HasValue)
            query = query.Where(x => x.CandidateId == candidateId.Value);

        return await query.SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<CandidateDataExport> ExportCandidateDataAsync(Guid candidateId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == candidateId, cancellationToken) ?? throw new KeyNotFoundException("User not found.");
        var applications = await db.JobApplications.AsNoTracking()
            .Include(a => a.JobOpening)
            .Include(a => a.StatusHistory)
            .Include(a => a.Resume).ThenInclude(r => r!.Evaluation)
            .Include(a => a.QuizAttempts).ThenInclude(q => q.Quiz)
            .Include(a => a.Interviews)
            .Where(a => a.CandidateId == candidateId)
            .OrderByDescending(a => a.AppliedUtc)
            .ToListAsync(cancellationToken);
        var notifications = await db.Notifications.AsNoTracking().Where(n => n.UserId == candidateId).OrderByDescending(n => n.CreatedUtc).Take(500).ToListAsync(cancellationToken);
        return new CandidateDataExport(
            DateTime.UtcNow, user.DisplayName, user.Email ?? string.Empty, user.PhoneNumber, user.Address, user.Bio,
            applications.Select(a => new ExportedApplication(
                a.JobOpening.Title, a.JobOpening.Department, a.AppliedUtc, a.Status.ToString(), a.CoverLetter, a.AdditionalInformation, a.ConsentGivenUtc,
                a.Resume?.OriginalFileName, a.Resume?.Evaluation?.MatchScore,
                a.QuizAttempts.Select(q => $"{q.Quiz?.Title ?? "Quiz"}: {(q.CompletedUtc is null ? "in progress" : $"{q.ScorePercentage:0.##}% ({(q.Passed == true ? "passed" : "not passed")})")}").ToList(),
                a.Interviews.Select(i => $"{i.Type} interview on {i.ScheduledUtc:u} ({i.Status})").ToList(),
                a.StatusHistory.OrderBy(h => h.ChangedUtc).Select(h => $"{h.ChangedUtc:u} {h.Status}").ToList())).ToList(),
            notifications.Select(n => $"{n.CreatedUtc:u} {n.Title}: {n.Message}").ToList());
    }

    public Task<JobApplication?> GetCandidateApplicationAsync(
        Guid id,
        Guid candidateId,
        CancellationToken cancellationToken = default)
        => db.JobApplications
            .AsNoTracking()
            // No status filter on the job: closed, archived and unpublished jobs must stay reachable for the candidate's history.
            .Include(x => x.JobOpening)
            .Include(x => x.StatusHistory)
            .Include(x => x.Resume).ThenInclude(r => r!.Evaluation)
            .Include(x => x.QuizAttempts).ThenInclude(a => a.Quiz)
            .Include(x => x.VideoSubmissions)
            .Include(x => x.Interviews)
            .Include(x => x.Offer)
            .Include(x => x.LmsAccess)
            .SingleOrDefaultAsync(x => x.Id == id && x.CandidateId == candidateId, cancellationToken);

    public Task<VideoSubmission?> GetVideoAsync(
        Guid videoSubmissionId,
        CancellationToken cancellationToken = default)
        => db.VideoSubmissions
            .AsNoTracking()
            .Include(x => x.JobApplication)
                .ThenInclude(a => a.JobOpening)
            .SingleOrDefaultAsync(x => x.Id == videoSubmissionId, cancellationToken);

    public Task<Interview?> GetInterviewAsync(
        Guid interviewId,
        CancellationToken cancellationToken = default)
        => db.Interviews
            .AsNoTracking()
            .Include(x => x.JobApplication)
                .ThenInclude(a => a.JobOpening)
            .SingleOrDefaultAsync(x => x.Id == interviewId, cancellationToken);

    public Task<bool> HasAppliedAsync(
        Guid candidateId,
        Guid jobId,
        CancellationToken cancellationToken = default)
        => db.JobApplications.AnyAsync(
            x => x.CandidateId == candidateId &&
                 x.JobOpeningId == jobId,
            cancellationToken);

    public async Task<JobApplication> SubmitAsync(
        Guid candidateId,
        Guid jobId,
        string? coverLetter,
        string? additionalInformation,
        StoredFile resume,
        CancellationToken cancellationToken = default,
        DateTime? consentGivenUtc = null)
    {
        var job = await db.JobOpenings
            .SingleOrDefaultAsync(
                x => x.Id == jobId && x.Status == JobStatus.Published,
                cancellationToken)
            ?? throw new InvalidOperationException(
                "This job is not available for applications.");

        if (job.ClosingUtc.HasValue &&
            job.ClosingUtc.Value < DateTime.UtcNow)
            throw new InvalidOperationException(
                "The application deadline has passed.");

        if (await HasAppliedAsync(candidateId, jobId, cancellationToken))
            throw new InvalidOperationException(
                "You have already applied for this job.");

        var application = new JobApplication
        {
            JobOpeningId = jobId,
            CandidateId = candidateId,
            Status = ApplicationStatus.Submitted,
            CoverLetter = coverLetter?.Trim(),
            AdditionalInformation = additionalInformation?.Trim(),
            ConsentGivenUtc = consentGivenUtc
        };

        db.JobApplications.Add(application);

        db.Resumes.Add(new Resume
        {
            JobApplicationId = application.Id,
            OriginalFileName = resume.OriginalFileName,
            StoragePath = resume.StoragePath,
            ContentType = resume.ContentType,
            FileSizeBytes = resume.Size
        });

        db.StatusHistories.Add(new ApplicationStatusHistory
        {
            JobApplicationId = application.Id,
            Status = ApplicationStatus.Submitted,
            ChangedById = candidateId,
            Comment = "Application submitted and CV uploaded."
        });

        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            // Double-click or two tabs: the unique (job, candidate) index rejected the second insert.
            db.ChangeTracker.Clear();
            if (await HasAppliedAsync(candidateId, jobId, cancellationToken)) throw new InvalidOperationException("You have already applied for this job.");
            throw;
        }

        return application;
    }

    public async Task AddNoteAsync(
        Guid id,
        Guid authorId,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(body))
            throw new InvalidOperationException("Note cannot be empty.");

        if (!await db.JobApplications.AnyAsync(
                x => x.Id == id, cancellationToken))
            throw new KeyNotFoundException("Application not found.");

        db.ApplicationNotes.Add(new ApplicationNote
        {
            JobApplicationId = id,
            AuthorId = authorId,
            Body = body.Trim()
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<ApplicationListItem> Query(
        IQueryable<JobApplication> source)
    {
        return source.AsNoTracking().Select(x =>
            new ApplicationListItem(
                x.Id,
                x.JobOpeningId,
                x.CandidateId,
                x.JobOpening.Title,
                x.JobOpening.Department,
                x.Candidate.DisplayName,
                x.Candidate.Email!,
                x.Status,
                x.AppliedUtc,
                x.Resume != null && x.Resume.Evaluation != null
                    ? x.Resume.Evaluation.MatchScore
                    : null,
                x.QuizAttempts
                    .OrderByDescending(a => a.StartedUtc)
                    .Select(a => a.ScorePercentage)
                    .FirstOrDefault(),
                x.JobOpening.Status,
                x.UpdatedUtc ?? x.AppliedUtc
            ));
    }
}
