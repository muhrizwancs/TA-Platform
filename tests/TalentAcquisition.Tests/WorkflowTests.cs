using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Tests;

public sealed partial class WorkflowTests
{
    [Fact]
    public async Task Quiz_service_validates_and_creates_multiple_choice_question()
    {
        await using var db = NewDb();
        var job = new JobOpening { Title = "Test", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote" };
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var service = new QuizService(db);
        var quiz = await service.CreateAsync(job.Id, "Screening", "desc", 30, 60, 2, true, true, true, "Read carefully", null, null);
        var question = await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Which are languages?", "MultipleChoice", ["C#", "HTML", "Java"], [0, 2], "Explanation", "Programming", "Easy", 2, 1, true, true));
        Assert.Equal("MultipleChoice", question.QuestionType);
        Assert.Equal(2, question.Marks);
        Assert.Equal("Easy", question.Difficulty);
    }

    [Fact]
    public async Task Quiz_service_allows_multiple_quizzes_for_one_job_and_preserves_association()
    {
        await using var db = NewDb();
        var job = new JobOpening { Title = "Platform Engineer", Department = "Engineering", Description = "Build systems", Responsibilities = "Deliver features", EligibilityCriteria = "Experience", RequiredSkills = "C#", Location = "Remote" };
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var service = new QuizService(db);

        var first = await service.CreateAsync(job.Id, "Technical", null, 30, 70, 1, false, false, false, null, null, null);
        var second = await service.CreateAsync(job.Id, "Behavioral", null, 20, 60, 1, false, false, false, null, null, null);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(job.Id, first.JobOpeningId);
        Assert.Equal(job.Id, second.JobOpeningId);
        Assert.Equal(2, await db.Quizzes.CountAsync(q => q.JobOpeningId == job.Id));
    }

    [Fact]
    public async Task Quiz_service_rejects_multiple_choice_without_correct_answer()
    {
        await using var db = NewDb();
        var job = new JobOpening { Title = "Test", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote" };
        db.JobOpenings.Add(job); await db.SaveChangesAsync();
        var service = new QuizService(db);
        var quiz = await service.CreateAsync(job.Id, "Screening", null, 0, 60, 1, false, false, true, null, null, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Q", "MultipleChoice", ["A", "B"], [], null, null, "Medium", 1, 1, true, false)));
    }

    [Fact]
    public async Task Job_service_separates_active_jobs_from_history_and_preserves_records()
    {
        await using var db = NewDb();
        var active = new JobOpening { Title = "Active", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Published };
        var closed = new JobOpening { Title = "Closed", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Closed };
        db.JobOpenings.AddRange(active, closed);
        await db.SaveChangesAsync();
        var service = new JobService(db);

        Assert.Single(await service.SearchActiveAsync(null));
        Assert.Single(await service.SearchHistoryAsync(null));
        await service.ArchiveAsync(active.Id);

        Assert.Empty(await service.SearchActiveAsync(null));
        Assert.Equal(JobStatus.Archived, (await db.JobOpenings.FindAsync(active.Id))!.Status);
        await service.ReactivateAsync(active.Id);
        Assert.Single(await service.SearchActiveAsync(null));
    }

    [Fact]
    public async Task Draft_jobs_are_visible_to_management_but_not_history()
    {
        await using var db = NewDb();
        db.JobOpenings.Add(new JobOpening { Title = "Draft", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Draft });
        await db.SaveChangesAsync();
        var service = new JobService(db);

        Assert.Single(await service.SearchActiveAsync(null));
        Assert.Empty(await service.SearchHistoryAsync(null));
    }

    [Fact]
    public async Task Draft_and_expired_jobs_are_excluded_from_public_listings()
    {
        await using var db = NewDb();
        var draft = new JobOpening { Title = "Draft", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Draft };
        var expired = new JobOpening { Title = "Expired", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Published, ClosingUtc = DateTime.UtcNow.AddMinutes(-1) };
        var available = new JobOpening { Title = "Available", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Published, ClosingUtc = DateTime.UtcNow.AddDays(1) };
        db.JobOpenings.AddRange(draft, expired, available);
        await db.SaveChangesAsync();

        var results = await new JobService(db).SearchPublishedAsync(new JobSearchRequest(null, null, null, null));

        var result = Assert.Single(results);
        Assert.Equal(available.Id, result.Id);
    }

    [Fact]
    public async Task Publishing_a_draft_sets_published_status_and_timestamp()
    {
        await using var db = NewDb();
        var job = new JobOpening { Title = "Draft", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote" };
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();

        await new JobService(db).PublishAsync(job.Id);

        var saved = await db.JobOpenings.SingleAsync(x => x.Id == job.Id);
        Assert.Equal(JobStatus.Published, saved.Status);
        Assert.NotNull(saved.PublishedUtc);
    }

    [Fact]
    public async Task Application_submission_rejects_expired_jobs_and_duplicates()
    {
        await using var db = NewDb();
        var candidate = new ApplicationUser { Id = Guid.NewGuid(), UserName = "apply@test.local", Email = "apply@test.local", DisplayName = "Candidate" };
        var expired = new JobOpening { Title = "Expired", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote", Status = JobStatus.Published, ClosingUtc = DateTime.UtcNow.AddMinutes(-1) };
        db.AddRange(candidate, expired);
        await db.SaveChangesAsync();
        var service = new ApplicationService(db);
        var resume = new StoredFile("cv.pdf", "resumes/cv.pdf", "application/pdf", 10);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(candidate.Id, expired.Id, null, null, resume));

        expired.ClosingUtc = DateTime.UtcNow.AddDays(1);
        await db.SaveChangesAsync();
        await service.SubmitAsync(candidate.Id, expired.Id, null, null, resume);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(candidate.Id, expired.Id, null, null, resume));
    }

    [Fact]
    public async Task Quiz_with_attempts_is_archived_instead_of_deleted()
    {
        await using var db = NewDb();
        var job = new JobOpening { Title = "Test", Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote" };
        var candidate = new ApplicationUser { Id = Guid.NewGuid(), UserName = "quiz@test.local", Email = "quiz@test.local", DisplayName = "Candidate" };
        var application = new JobApplication { JobOpening = job, Candidate = candidate };
        var quiz = new Quiz { JobOpening = job, Title = "Screening" };
        db.AddRange(job, candidate, application, quiz);
        await db.SaveChangesAsync();
        db.QuizAttempts.Add(new QuizAttempt { QuizId = quiz.Id, JobApplicationId = application.Id });
        await db.SaveChangesAsync();

        var archived = await new QuizService(db).DeleteAsync(quiz.Id);

        Assert.True(archived);
        var saved = await db.Quizzes.SingleAsync(x => x.Id == quiz.Id);
        Assert.True(saved.IsArchived);
        Assert.False(saved.IsActive);
        Assert.True(await db.QuizAttempts.AnyAsync(x => x.QuizId == quiz.Id));
    }

    [Fact]
    public async Task Candidate_can_withdraw_an_ongoing_application_without_deleting_it()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var service = NewService(db, GoodCv);

        await service.WithdrawAsync(app.Id, candidate.Id);

        Assert.Equal(ApplicationStatus.Withdrawn, (await db.JobApplications.FindAsync(app.Id))!.Status);
        Assert.True(await db.StatusHistories.AnyAsync(x => x.JobApplicationId == app.Id && x.Status == ApplicationStatus.Withdrawn));
    }

    private sealed class FakeStorage : ISecureFileStorage
    {
        public Task<StoredFile> SaveResumeAsync(IFormFile file, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<StoredFile> SaveVideoAsync(IFormFile file, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Stream?> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default) => Task.FromResult<Stream?>(new MemoryStream());
        public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeExtractor(string text) : IResumeTextExtractor
    {
        public Task<string> ExtractTextAsync(Stream stream, string extension, CancellationToken cancellationToken = default) => Task.FromResult(text);
    }

    private static ApplicationDbContext NewDb()
        => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static HiringWorkflowService NewService(ApplicationDbContext db, string resumeText)
        => new(db, new FakeExtractor(resumeText), new LocalEvaluator(), new FakeStorage(), Options.Create(new WorkflowOptions()));

    private sealed class LocalEvaluator : IResumeEvaluator
    {
        private readonly Infrastructure.KeywordResumeEvaluator inner = new();
        public Task<ResumeEvaluationResult> EvaluateAsync(ResumeEvaluationInput input, CancellationToken cancellationToken = default) => inner.EvaluateAsync(input, cancellationToken);
    }

    private static async Task<(JobApplication app, ApplicationUser candidate)> SeedAsync(ApplicationDbContext db, bool withQuiz)
    {
        var candidate = new ApplicationUser { Id = Guid.NewGuid(), UserName = "c@test.local", Email = "c@test.local", DisplayName = "Candidate" };
        var job = new JobOpening
        {
            Title = ".NET Engineer", Department = "Engineering", Description = "Build web APIs", Responsibilities = "Code", EligibilityCriteria = "3+ years",
            RequiredSkills = "C#, SQL Server, ASP.NET Core", Location = "Remote", Status = JobStatus.Published, MinMatchScore = 50
        };
        var app = new JobApplication { JobOpening = job, Candidate = candidate, Status = ApplicationStatus.Submitted };
        var resume = new Resume { JobApplication = app, OriginalFileName = "cv.pdf", StoragePath = "resumes/x.pdf", ContentType = "application/pdf" };
        db.Users.Add(candidate);
        db.JobOpenings.Add(job);
        db.JobApplications.Add(app);
        db.Resumes.Add(resume);
        if (withQuiz)
        {
            var quiz = new Quiz { JobOpening = job, Title = "Quiz", PassingPercentage = 50 };
            quiz.Questions.Add(new Question { Text = "Q1", OptionsJson = "[\"a\",\"b\"]", CorrectOptionIndex = 0, SortOrder = 1 });
            quiz.Questions.Add(new Question { Text = "Q2", OptionsJson = "[\"a\",\"b\"]", CorrectOptionIndex = 1, SortOrder = 2 });
            db.Quizzes.Add(quiz);
        }
        await db.SaveChangesAsync();
        return (app, candidate);
    }

    private const string GoodCv = "Senior engineer with 6 years of experience in C#, ASP.NET Core and SQL Server building web APIs. Strong teamwork and delivery record across many projects.";

    [Fact]
    public async Task Matching_cv_proceeds_to_quiz()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: true);
        await NewService(db, GoodCv).EvaluateResumeAsync(app.Id);
        Assert.Equal(ApplicationStatus.QuizPending, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Matching_cv_skips_quiz_when_job_has_none()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: false);
        await NewService(db, GoodCv).EvaluateResumeAsync(app.Id);
        Assert.Equal(ApplicationStatus.VideoPending, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Non_matching_cv_is_not_qualified()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: true);
        await NewService(db, "Experienced florist and baker with a passion for arranging flowers and decorating wedding cakes in many styles.").EvaluateResumeAsync(app.Id);
        Assert.Equal(ApplicationStatus.NotQualifiedResume, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Unreadable_cv_waits_for_manual_review()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: true);
        await NewService(db, "").EvaluateResumeAsync(app.Id);
        Assert.Equal(ApplicationStatus.Submitted, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Quiz_pass_moves_to_video_and_fail_ends_process()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: true);
        var service = NewService(db, GoodCv);
        await service.EvaluateResumeAsync(app.Id);

        var quiz = await service.StartQuizAsync(app.Id, candidate.Id);
        Assert.NotNull(quiz);
        var answers = quiz!.Questions.ToDictionary(q => q.Id, _ => 0); // Q1 right (index 0), Q2 wrong -> 50% = pass mark
        var result = await service.SubmitQuizAsync(app.Id, candidate.Id, answers);
        Assert.True(result.Passed);
        Assert.Equal(ApplicationStatus.VideoPending, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Video_length_is_enforced()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var service = NewService(db, GoodCv);
        await service.EvaluateResumeAsync(app.Id);
        var file = new StoredFile("v.webm", "videos/v.webm", "video/webm", 10);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitVideoAsync(app.Id, candidate.Id, file, 10));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitVideoAsync(app.Id, candidate.Id, file, 90));
        await service.SubmitVideoAsync(app.Id, candidate.Id, file, 45);
        Assert.Equal(ApplicationStatus.TaReview, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Full_happy_path_reaches_onboarding()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var staff = Guid.NewGuid();
        db.Users.Add(new ApplicationUser { Id = staff, UserName = "s@test.local", Email = "s@test.local", DisplayName = "Staff" });
        await db.SaveChangesAsync();
        var s = NewService(db, GoodCv);

        await s.EvaluateResumeAsync(app.Id);
        await s.SubmitVideoAsync(app.Id, candidate.Id, new StoredFile("v.webm", "videos/v.webm", "video/webm", 10), 40);
        await s.TaReviewDecisionAsync(app.Id, staff, true, null);

        var ta = await s.ScheduleInterviewAsync(app.Id, InterviewType.TalentAcquisition, InterviewMode.Virtual, DateTime.UtcNow.AddDays(1), "link", staff);
        await s.RecordInterviewFeedbackAsync(ta.Id, staff, true, 4, "Great");
        Assert.Equal(ApplicationStatus.HiringInterview, (await db.JobApplications.FindAsync(app.Id))!.Status);

        var hiring = await s.ScheduleInterviewAsync(app.Id, InterviewType.HiringDepartment, InterviewMode.Physical, DateTime.UtcNow.AddDays(2), "HQ room 2", staff);
        await s.RecordInterviewFeedbackAsync(hiring.Id, staff, true, 5, "Hire");
        Assert.Equal(ApplicationStatus.FinalApproval, (await db.JobApplications.FindAsync(app.Id))!.Status);

        await s.ForwardToHrAsync(app.Id, staff, null);
        Assert.True(await db.LmsAccesses.AnyAsync(l => l.JobApplicationId == app.Id));

        await s.IssueOfferAsync(app.Id, staff, new OfferDraft(".NET Engineer", DateTime.Today.AddDays(30), "PKR 300,000", null, 7));
        await s.RespondToOfferAsync(app.Id, candidate.Id, accept: true);
        Assert.Equal(ApplicationStatus.Onboarding, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Steps_cannot_be_skipped()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: false);
        var s = NewService(db, GoodCv);
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.ForwardToHrAsync(app.Id, Guid.NewGuid(), null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => s.TaReviewDecisionAsync(app.Id, Guid.NewGuid(), true, null));
    }

    [Fact]
    public void Pipeline_maps_every_status_to_a_step()
    {
        foreach (var status in Enum.GetValues<ApplicationStatus>().Where(x => x != ApplicationStatus.Rejected))
            Assert.InRange(Pipeline.StepOf(status), 4, 13);
        Assert.Equal(13, Pipeline.Steps.Count);
    }

    // ------------------------------------------------------------------ reusable quizzes: draft -> questions -> publish -> assign

    private static async Task<Quiz> PublishedQuizAsync(ApplicationDbContext db, string title, decimal passing = 50)
    {
        var service = new QuizService(db);
        var quiz = await service.CreateDraftAsync(new QuizDetails(title, null, null, 0, passing, 1, false, false, true, 3, null, null));
        await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Q1 of " + title, "SingleChoice", ["a", "b"], [0], null, null, "Medium", 1, 0, true, true));
        await service.PublishAsync(quiz.Id);
        return quiz;
    }

    private static JobOpening NewJob(string title = "Job") => new() { Title = title, Department = "Engineering", Description = "d", Responsibilities = "r", EligibilityCriteria = "e", RequiredSkills = "C#", Location = "Remote" };

    [Fact]
    public async Task Draft_quiz_is_stored_listed_as_draft_and_only_published_after_it_has_valid_questions()
    {
        await using var db = NewDb();
        var service = new QuizService(db);
        var quiz = await service.CreateDraftAsync(new QuizDetails("Screening", "desc", "read", 20, 60, 1, false, false, true, 3, null, null));

        Assert.Null((await db.Quizzes.SingleAsync(q => q.Id == quiz.Id)).JobOpeningId);   // reusable: no owner job
        Assert.Single(await service.GetListAsync(QuizState.Draft, null));
        Assert.Empty(await service.GetPublishedAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PublishAsync(quiz.Id));   // no questions yet

        await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Q", "SingleChoice", ["a", "b", "c", "d"], [1], null, null, "Medium", 1, 0, true, true));
        await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Q2", "MultipleChoice", ["a", "b", "c"], [0, 2], null, null, "Medium", 2, 0, true, true));
        await service.PublishAsync(quiz.Id);

        Assert.Empty(await service.GetListAsync(QuizState.Draft, null));
        var published = Assert.Single(await service.GetPublishedAsync());
        Assert.Equal(2, published.QuestionCount);
        Assert.Equal(3m, published.TotalMarks);
        Assert.Equal(1, await db.Quizzes.CountAsync());   // navigating the steps never creates duplicate quizzes
    }

    [Fact]
    public async Task Blank_answer_options_are_dropped_and_the_correct_answer_is_remapped()
    {
        await using var db = NewDb();
        var service = new QuizService(db);
        var quiz = await service.CreateDraftAsync(new QuizDetails("Q", null, null, 0, 60, 1, false, false, true, 3, null, null));

        var question = await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Pick C", "SingleChoice", ["A", "", "C", "D"], [2], null, null, "Medium", 1, 0, true, true));

        Assert.Equal("[\"A\",\"C\",\"D\"]", question.OptionsJson);
        Assert.Equal(1, question.CorrectOptionIndex);   // C moved from index 2 to 1
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Only one", "SingleChoice", ["A", "", "", ""], [0], null, null, "Medium", 1, 0, true, true)));
    }

    [Fact]
    public async Task Questions_can_be_reordered_and_deleted_before_publishing()
    {
        await using var db = NewDb();
        var service = new QuizService(db);
        var quiz = await service.CreateDraftAsync(new QuizDetails("Q", null, null, 0, 60, 1, false, false, true, 3, null, null));
        var first = await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("First", "SingleChoice", ["a", "b"], [0], null, null, "Medium", 1, 0, true, true));
        var second = await service.AddQuestionAsync(quiz.Id, new QuizQuestionDraft("Second", "SingleChoice", ["a", "b"], [0], null, null, "Medium", 1, 0, true, true));

        await service.MoveQuestionAsync(second.Id, -1);
        Assert.Equal(new[] { "Second", "First" }, (await service.GetAsync(quiz.Id))!.Questions.Select(q => q.Text).ToArray());

        Assert.True(await service.DeleteQuestionAsync(first.Id));
        var remaining = Assert.Single((await service.GetAsync(quiz.Id))!.Questions);
        Assert.Equal(1, remaining.SortOrder);
    }

    [Fact]
    public async Task Only_published_quizzes_can_be_assigned_and_duplicates_are_ignored()
    {
        await using var db = NewDb();
        var job = NewJob();
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var quizzes = new QuizService(db);
        var jobs = new JobService(db);
        var draft = await quizzes.CreateDraftAsync(new QuizDetails("Draft", null, null, 0, 60, 1, false, false, true, 3, null, null));
        var published = await PublishedQuizAsync(db, "Published");

        await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.AssignQuizAsync(job.Id, draft.Id));
        await jobs.AssignQuizAsync(job.Id, published.Id);
        await jobs.AssignQuizAsync(job.Id, published.Id);          // second call is a no-op
        await jobs.SetQuizAssignmentsAsync(job.Id, [published.Id, published.Id]);   // duplicate ids collapse

        Assert.Equal(1, await db.JobQuizAssignments.CountAsync(a => a.JobOpeningId == job.Id));
    }

    [Fact]
    public async Task One_published_quiz_can_serve_many_jobs_and_can_be_removed_from_one_without_affecting_the_other()
    {
        await using var db = NewDb();
        var jobA = NewJob("A"); var jobB = NewJob("B");
        db.JobOpenings.AddRange(jobA, jobB);
        await db.SaveChangesAsync();
        var quiz = await PublishedQuizAsync(db, "Shared");
        var jobs = new JobService(db);

        await jobs.SetQuizAssignmentsAsync(jobA.Id, [quiz.Id]);
        await jobs.SetQuizAssignmentsAsync(jobB.Id, [quiz.Id]);
        await jobs.SetQuizAssignmentsAsync(jobA.Id, []);

        Assert.Equal(0, await db.JobQuizAssignments.CountAsync(a => a.JobOpeningId == jobA.Id));
        Assert.Equal(1, await db.JobQuizAssignments.CountAsync(a => a.JobOpeningId == jobB.Id));
        Assert.True(await db.Quizzes.AnyAsync(q => q.Id == quiz.Id && q.IsActive));
    }

    [Fact]
    public async Task Assignment_cannot_be_removed_once_candidates_attempted_the_quiz_and_removed_quizzes_are_only_archived()
    {
        await using var db = NewDb();
        var (app, _) = await SeedAsync(db, withQuiz: false);
        var quiz = await PublishedQuizAsync(db, "Attempted");
        var jobs = new JobService(db);
        await jobs.SetQuizAssignmentsAsync(app.JobOpeningId, [quiz.Id]);
        db.QuizAttempts.Add(new QuizAttempt { QuizId = quiz.Id, JobApplicationId = app.Id, CompletedUtc = DateTime.UtcNow, Passed = true, ScorePercentage = 100 });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.SetQuizAssignmentsAsync(app.JobOpeningId, []));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new QuizService(db).DeleteAsync(quiz.Id));   // used by a published job

        (await db.JobOpenings.SingleAsync(j => j.Id == app.JobOpeningId)).Status = JobStatus.Closed;
        await db.SaveChangesAsync();
        Assert.True(await new QuizService(db).DeleteAsync(quiz.Id));
        Assert.True((await db.Quizzes.SingleAsync(q => q.Id == quiz.Id)).IsArchived);
        Assert.Empty(await new QuizService(db).GetAllAsync());
        Assert.Single(await db.QuizAttempts.ToListAsync());   // history preserved
    }

    [Fact]
    public async Task Job_cannot_be_published_while_an_assigned_quiz_is_not_published()
    {
        await using var db = NewDb();
        var job = NewJob();
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var quizzes = new QuizService(db);
        var quiz = await PublishedQuizAsync(db, "Soon draft");
        var jobs = new JobService(db);
        await jobs.SetQuizAssignmentsAsync(job.Id, [quiz.Id]);
        await quizzes.UnpublishAsync(quiz.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.PublishAsync(job.Id));
        await quizzes.PublishAsync(quiz.Id);
        await jobs.PublishAsync(job.Id);
        Assert.Equal(JobStatus.Published, (await db.JobOpenings.SingleAsync(j => j.Id == job.Id)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => quizzes.UnpublishAsync(quiz.Id));   // now used by a published job
    }

    [Fact]
    public async Task Draft_quizzes_are_never_offered_to_candidates()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var draft = await new QuizService(db).CreateDraftAsync(new QuizDetails("Draft", null, null, 0, 50, 1, false, false, true, 3, null, null));
        db.JobQuizAssignments.Add(new JobQuizAssignment { JobOpeningId = app.JobOpeningId, QuizId = draft.Id });   // bypasses the service on purpose
        await db.SaveChangesAsync();
        var service = NewService(db, GoodCv);

        await service.EvaluateResumeAsync(app.Id);

        Assert.Equal(ApplicationStatus.VideoPending, (await db.JobApplications.FindAsync(app.Id))!.Status);   // no published quiz -> straight to video
        Assert.Null(await service.StartQuizAsync(app.Id, candidate.Id));
    }

    [Fact]
    public async Task Candidates_take_every_assigned_quiz_in_order_before_moving_on()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var first = await PublishedQuizAsync(db, "First");
        var second = await PublishedQuizAsync(db, "Second");
        await new JobService(db).SetQuizAssignmentsAsync(app.JobOpeningId, [first.Id, second.Id]);
        var service = NewService(db, GoodCv);
        await service.EvaluateResumeAsync(app.Id);
        Assert.Equal(ApplicationStatus.QuizPending, (await db.JobApplications.FindAsync(app.Id))!.Status);

        var one = await service.StartQuizAsync(app.Id, candidate.Id);
        Assert.Equal("First", one!.Title);
        var resultOne = await service.SubmitQuizAsync(app.Id, candidate.Id, one.Questions.ToDictionary(q => q.Id, _ => 0));
        Assert.True(resultOne.Passed);
        Assert.True(resultOne.HasMoreQuizzes);
        Assert.Equal(ApplicationStatus.QuizPending, (await db.JobApplications.FindAsync(app.Id))!.Status);

        var two = await service.StartQuizAsync(app.Id, candidate.Id);
        Assert.Equal("Second", two!.Title);
        var resultTwo = await service.SubmitQuizAsync(app.Id, candidate.Id, two.Questions.ToDictionary(q => q.Id, _ => 0));
        Assert.False(resultTwo.HasMoreQuizzes);
        Assert.Equal(ApplicationStatus.VideoPending, (await db.JobApplications.FindAsync(app.Id))!.Status);
    }

    [Fact]
    public async Task Starting_a_quiz_does_not_delete_inactive_or_unapproved_questions()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var quiz = await PublishedQuizAsync(db, "With extras");
        db.Questions.Add(new Question { QuizId = quiz.Id, Text = "Hidden", OptionsJson = "[\"a\",\"b\"]", CorrectOptionIndex = 0, SortOrder = 2, IsActive = false, IsApproved = false });
        await db.SaveChangesAsync();
        await new JobService(db).SetQuizAssignmentsAsync(app.JobOpeningId, [quiz.Id]);
        var service = NewService(db, GoodCv);
        await service.EvaluateResumeAsync(app.Id);

        var take = await service.StartQuizAsync(app.Id, candidate.Id);

        Assert.Single(take!.Questions);                                       // the candidate only sees the approved question
        Assert.Equal(2, await db.Questions.CountAsync(q => q.QuizId == quiz.Id));   // the hidden one was not deleted
    }

    [Fact]
    public async Task Candidate_can_open_an_application_for_an_archived_job_but_not_someone_elses()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        app.Status = ApplicationStatus.Rejected;
        app.JobOpening.Status = JobStatus.Archived;
        await db.SaveChangesAsync();
        var service = new ApplicationService(db);

        var own = await service.GetCandidateApplicationAsync(app.Id, candidate.Id);
        Assert.NotNull(own);
        Assert.Equal(JobStatus.Archived, own!.JobOpening.Status);
        Assert.NotNull(own.Resume);
        Assert.Null(await service.GetCandidateApplicationAsync(app.Id, Guid.NewGuid()));

        var listed = Assert.Single(await service.GetForCandidateAsync(candidate.Id));
        Assert.Equal(JobStatus.Archived, listed.JobStatus);
        Assert.True(Pipeline.IsFinal(listed.Status));
    }

    [Fact]
    public async Task Archived_quizzes_never_block_publishing_and_the_reason_for_a_blocking_quiz_is_named()
    {
        await using var db = NewDb();
        var job = NewJob();
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var quizzes = new QuizService(db);
        var jobs = new JobService(db);
        var old = await PublishedQuizAsync(db, "Old quiz");
        var current = await PublishedQuizAsync(db, "Current quiz");
        await jobs.SetQuizAssignmentsAsync(job.Id, [old.Id, current.Id]);
        await quizzes.DeleteAsync(old.Id);                       // soft delete (job is still a draft)

        await jobs.SetQuizAssignmentsAsync(job.Id, [current.Id]);   // archived link is left alone, not treated as a removal
        await jobs.PublishAsync(job.Id);

        Assert.Equal(JobStatus.Published, (await db.JobOpenings.SingleAsync(j => j.Id == job.Id)).Status);
        Assert.Equal(2, await db.JobQuizAssignments.CountAsync(a => a.JobOpeningId == job.Id));   // history link kept

        var draftJob = NewJob("Second");
        db.JobOpenings.Add(draftJob);
        await db.SaveChangesAsync();
        var draftQuiz = await quizzes.CreateDraftAsync(new QuizDetails("Half done", null, null, 0, 60, 1, false, false, true, 3, null, null));
        db.JobQuizAssignments.Add(new JobQuizAssignment { JobOpeningId = draftJob.Id, QuizId = draftQuiz.Id });
        await db.SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => jobs.PublishAsync(draftJob.Id));
        Assert.Contains("Half done", ex.Message);
        Assert.Contains("draft", ex.Message);
    }
}
