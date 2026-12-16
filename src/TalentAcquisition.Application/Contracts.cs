using Microsoft.AspNetCore.Http;
using TalentAcquisition.Core;

namespace TalentAcquisition.Application;

public sealed record ExportedApplication(string JobTitle, string Department, DateTime AppliedUtc, string Status, string? CoverLetter, string? AdditionalInformation, DateTime? ConsentGivenUtc, string? CvFileName, decimal? CvMatchScore, IReadOnlyList<string> QuizResults, IReadOnlyList<string> Interviews, IReadOnlyList<string> StatusHistory);
public sealed record CandidateDataExport(DateTime ExportedUtc, string DisplayName, string Email, string? PhoneNumber, string? Address, string? Bio, IReadOnlyList<ExportedApplication> Applications, IReadOnlyList<string> Notifications);
public sealed record StoredFile(string OriginalFileName, string StoragePath, string ContentType, long Size);

// ---------- jobs ----------
public sealed record JobSearchRequest(string? Search, string? Department, string? Location, string? EmploymentType);
public sealed record JobListItem(Guid Id, string Title, string Department, string Location, string EmploymentType, int VacancyCount, DateTime? ClosingUtc, int ApplicationCount);

public interface IJobService
{
    Task<IReadOnlyList<JobListItem>> SearchPublishedAsync(JobSearchRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<JobOpening>> SearchAllAsync(string? search, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<JobOpening>> SearchActiveAsync(string? search, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<JobOpening>> SearchHistoryAsync(string? search, CancellationToken cancellationToken = default);
    Task<JobOpening?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobOpening?> GetForWorkflowAsync(Guid id, CancellationToken cancellationToken = default);
    Task<JobOpening> CreateAsync(JobOpening job, CancellationToken cancellationToken = default);
    Task UpdateAsync(JobOpening job, CancellationToken cancellationToken = default);
    Task UpdateVideoPromptAsync(Guid id, string prompt, CancellationToken cancellationToken = default);
    Task PublishAsync(Guid id, CancellationToken cancellationToken = default);
    Task UnpublishAsync(Guid id, CancellationToken cancellationToken = default);
    Task CloseAsync(Guid id, CancellationToken cancellationToken = default);
    Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default);
    Task ReactivateAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Links a published quiz to a job. Idempotent: assigning the same quiz twice is a no-op (no duplicates).</summary>
    Task AssignQuizAsync(Guid jobId, Guid quizId, CancellationToken cancellationToken = default);
    /// <summary>Removes the link. Refused when candidates already attempted the quiz for this job (history is preserved).</summary>
    Task UnassignQuizAsync(Guid jobId, Guid quizId, CancellationToken cancellationToken = default);
    /// <summary>Makes the job's quiz assignments equal to <paramref name="quizIds"/> in one transaction.</summary>
    Task SetQuizAssignmentsAsync(Guid jobId, IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default);
}

// ---------- applications ----------
public sealed record ApplicationListItem(
    Guid Id, Guid JobOpeningId, Guid CandidateId, string JobTitle, string Department,
    string CandidateName, string CandidateEmail, ApplicationStatus Status, DateTime AppliedUtc,
    decimal? MatchScore, decimal? QuizScore, JobStatus JobStatus, DateTime LastUpdatedUtc);

public interface IApplicationService
{
    Task<IReadOnlyList<ApplicationListItem>> GetForCandidateAsync(Guid candidateId, CancellationToken cancellationToken = default);
    /// <param name="departmentScope">When set, only applications for jobs of this department are returned.</param>
    Task<IReadOnlyList<ApplicationListItem>> SearchAsync(Guid? jobId, IReadOnlyCollection<ApplicationStatus>? statuses, string? search, string? departmentScope, CancellationToken cancellationToken = default);
    Task<JobOpening?> GetJobAsync(Guid id, CancellationToken cancellationToken = default);
    /// <summary>Full application graph. When candidateId is given, returns null unless the application belongs to that candidate.</summary>
    Task<JobApplication?> GetAsync(Guid id, Guid? candidateId = null, CancellationToken cancellationToken = default);
    /// <summary>
    /// Candidate-safe application graph: only data a candidate may see (no staff notes, approvals, video reviews or interview feedback).
    /// Works for every job status (closed, archived, unpublished) and returns null unless the application belongs to <paramref name="candidateId"/>.
    /// </summary>
    Task<JobApplication?> GetCandidateApplicationAsync(Guid id, Guid candidateId, CancellationToken cancellationToken = default);
    Task<VideoSubmission?> GetVideoAsync(Guid videoSubmissionId, CancellationToken cancellationToken = default);
    Task<Interview?> GetInterviewAsync(Guid interviewId, CancellationToken cancellationToken = default);
    Task<bool> HasAppliedAsync(Guid candidateId, Guid jobId, CancellationToken cancellationToken = default);
    /// <summary>Steps 2-3: create the application together with the uploaded CV.</summary>
    Task<JobApplication> SubmitAsync(Guid candidateId, Guid jobId, string? coverLetter, string? additionalInformation, StoredFile resume, CancellationToken cancellationToken = default, DateTime? consentGivenUtc = null);
    /// <summary>Everything the platform holds about the candidate (self-service data export). Internal staff notes and decisions are not included.</summary>
    Task<CandidateDataExport> ExportCandidateDataAsync(Guid candidateId, CancellationToken cancellationToken = default);
    Task AddNoteAsync(Guid id, Guid authorId, string body, CancellationToken cancellationToken = default);
}

public interface ISecureFileStorage
{
    Task<StoredFile> SaveResumeAsync(IFormFile file, CancellationToken cancellationToken = default);
    Task<StoredFile> SaveVideoAsync(IFormFile file, CancellationToken cancellationToken = default);
    Task<Stream?> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default);
    Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default);
}

// ---------- step 4: AI resume evaluation ----------
public sealed record ResumeEvaluationInput(string JobTitle, string Description, string Responsibilities, string EligibilityCriteria, string RequiredSkills, string ResumeText, bool? UseAi = null);
public sealed record ResumeEvaluationResult(decimal Score, IReadOnlyList<string> MatchedSkills, IReadOnlyList<string> MissingSkills, string Summary, string Provider);

public interface IResumeTextExtractor
{
    Task<string> ExtractTextAsync(Stream stream, string extension, CancellationToken cancellationToken = default);
}

public interface IResumeEvaluator
{
    Task<ResumeEvaluationResult> EvaluateAsync(ResumeEvaluationInput input, CancellationToken cancellationToken = default);
}

// ---------- steps 5-13: the hiring workflow ----------
public sealed record QuizQuestionView(Guid Id, string Text, string Type, IReadOnlyList<string> Options, IReadOnlyList<int> OptionKeys, IReadOnlyList<int> SelectedOptions);
public sealed record QuizTakeModel(Guid ApplicationId, string JobTitle, string Title, decimal PassingPercentage, int TimeLimitMinutes, int RemainingSeconds, IReadOnlyList<QuizQuestionView> Questions, int CurrentQuestionIndex, int FocusLossCount, int FocusWarningThreshold);
public sealed record QuizResult(decimal ScorePercentage, bool Passed, int Correct, int Total, bool TimedOut, bool HasMoreQuizzes = false);
public sealed record QuizImportRow(string Question, string Type, IReadOnlyList<string> Options, IReadOnlyList<int> CorrectOptions, string? Explanation, decimal Marks, string? Category);
public sealed record QuizManagementView(Guid Id, Guid? JobOpeningId, string? JobTitle, string Title, string? Description, decimal PassingPercentage, int TimeLimitMinutes, int MaximumAttempts, bool IsActive, bool ShowResultsImmediately, int QuestionCount, decimal TotalMarks, DateTime CreatedUtc, QuizState State, int AssignedJobCount, int AttemptCount);
/// <summary>Everything the administrator enters in step 1 of the quiz wizard.</summary>
public sealed record QuizDetails(string Title, string? Description, string? Instructions, int TimeLimitMinutes, decimal PassingPercentage, int MaximumAttempts, bool ShuffleQuestions, bool ShuffleOptions, bool ShowResultsImmediately, int FocusWarningThreshold, DateTime? AvailableFromUtc, DateTime? AvailableUntilUtc);
public sealed record QuestionManagementView(Guid Id, Guid QuizId, string Text, string Type, IReadOnlyList<string> Options, IReadOnlyList<int> CorrectOptions, string? Explanation, string? Category, string Difficulty, decimal Marks, int SortOrder, bool IsActive, bool IsApproved);
public sealed record QuizQuestionDraft(string Text, string Type, IReadOnlyList<string> Options, IReadOnlyList<int> CorrectOptions, string? Explanation, string? Category, string Difficulty, decimal Marks, int SortOrder, bool IsActive, bool IsApproved);
public sealed record PdfQuestionReview(int Index, string Text, string Type, IReadOnlyList<string> Options, IReadOnlyList<int> CorrectOptions, string? Explanation, string? Category, string Difficulty, decimal Marks, bool IsApproved, string ReviewStatus);
public interface IQuizQuestionExtractor
{
    Task<IReadOnlyList<PdfQuestionReview>> ExtractAsync(Stream pdf, CancellationToken cancellationToken = default);
}
public interface IQuizQuestionAiExtractor
{
    Task<IReadOnlyList<PdfQuestionReview>> RefineAsync(string text, CancellationToken cancellationToken = default);
}
public sealed record QuizAttemptAdminView(Guid AttemptId, string CandidateName, string CandidateEmail, string JobTitle, string QuizTitle, DateTime StartedUtc, DateTime? SubmittedUtc, decimal? Score, bool? Passed, int FocusLossCount, string Status);
public sealed record OfferDraft(string PositionTitle, DateTime StartDate, string Compensation, string? AdditionalTerms, int ValidDays);

/// <summary>All state transitions of the 13-step flow. Rule violations throw InvalidOperationException.</summary>
public interface IHiringWorkflowService
{
    // step 4
    Task<ResumeEvaluation> EvaluateResumeAsync(Guid applicationId, CancellationToken cancellationToken = default);
    Task OverrideResumeDecisionAsync(Guid applicationId, Guid userId, bool proceed, string comment, CancellationToken cancellationToken = default);
    // step 5
    Task<QuizTakeModel?> StartQuizAsync(Guid applicationId, Guid candidateId, CancellationToken cancellationToken = default);
    Task SaveQuizAnswerAsync(Guid applicationId, Guid candidateId, Guid questionId, IReadOnlyList<int> selectedOptions, int questionIndex, CancellationToken cancellationToken = default);
    Task RecordQuizIntegrityEventAsync(Guid applicationId, Guid candidateId, string eventType, CancellationToken cancellationToken = default);
    Task<QuizResult> SubmitQuizAsync(Guid applicationId, Guid candidateId, IReadOnlyDictionary<Guid, int> answers, CancellationToken cancellationToken = default);
    Task<QuizResult> SubmitQuizSelectionsAsync(Guid applicationId, Guid candidateId, IReadOnlyDictionary<Guid, IReadOnlyList<int>> answers, CancellationToken cancellationToken = default);
    // step 6
    Task SubmitVideoAsync(Guid applicationId, Guid candidateId, StoredFile file, int durationSeconds, CancellationToken cancellationToken = default);
    Task ReviewVideoAsync(Guid videoSubmissionId, Guid reviewerId, VideoReviewDecision decision, string? comments, CancellationToken cancellationToken = default);
    // step 7
    Task TaReviewDecisionAsync(Guid applicationId, Guid reviewerId, bool proceed, string? comment, CancellationToken cancellationToken = default);
    // steps 8, 9 (and optional HR interview in step 12)
    Task<Interview> ScheduleInterviewAsync(Guid applicationId, InterviewType type, InterviewMode mode, DateTime scheduledUtc, string? details, Guid scheduledById, CancellationToken cancellationToken = default);
    Task RecordInterviewFeedbackAsync(Guid interviewId, Guid reviewerId, bool recommend, int rating, string comments, CancellationToken cancellationToken = default);
    // steps 10, 11
    Task ForwardToHrAsync(Guid applicationId, Guid userId, string? comment, CancellationToken cancellationToken = default);
    // step 12
    Task<Offer> IssueOfferAsync(Guid applicationId, Guid issuedById, OfferDraft draft, CancellationToken cancellationToken = default);
    // step 13
    Task RespondToOfferAsync(Guid applicationId, Guid candidateId, bool accept, CancellationToken cancellationToken = default);
    // any active stage
    Task RejectAsync(Guid applicationId, Guid userId, string reason, CancellationToken cancellationToken = default);
    Task WithdrawAsync(Guid applicationId, Guid candidateId, CancellationToken cancellationToken = default);
}

public interface IQuizService
{
    /// <summary>All non-archived quizzes (drafts and published).</summary>
    Task<IReadOnlyList<QuizManagementView>> GetAllAsync(CancellationToken cancellationToken = default);
    /// <summary>Filtered list for the Quizzes module. <paramref name="state"/> null = every non-archived quiz.</summary>
    Task<IReadOnlyList<QuizManagementView>> GetListAsync(QuizState? state, string? search, CancellationToken cancellationToken = default);
    /// <summary>Published quizzes only: the ones that may be assigned to jobs.</summary>
    Task<IReadOnlyList<QuizManagementView>> GetPublishedAsync(CancellationToken cancellationToken = default);
    /// <summary>The quiz with its questions (ordered) or null. Archived quizzes are returned too; callers decide.</summary>
    Task<Quiz?> GetAsync(Guid quizId, CancellationToken cancellationToken = default);
    /// <summary>Wizard step 1: validates and stores a new quiz with Draft state (no owner job).</summary>
    Task<Quiz> CreateDraftAsync(QuizDetails details, CancellationToken cancellationToken = default);
    /// <summary>Updates the quiz details without touching its publication state.</summary>
    Task UpdateDetailsAsync(Guid quizId, QuizDetails details, CancellationToken cancellationToken = default);
    /// <summary>Why the quiz cannot be published yet (empty = ready).</summary>
    Task<IReadOnlyList<string>> GetPublishIssuesAsync(Guid quizId, CancellationToken cancellationToken = default);
    Task PublishAsync(Guid quizId, CancellationToken cancellationToken = default);
    /// <summary>Back to Draft. Refused while the quiz is assigned to a published job.</summary>
    Task UnpublishAsync(Guid quizId, CancellationToken cancellationToken = default);
    /// <summary>Moves a question one position up (-1) or down (+1) within its quiz.</summary>
    Task MoveQuestionAsync(Guid questionId, int direction, CancellationToken cancellationToken = default);
    /// <summary>Stores extracted PDF questions as inactive, unapproved questions awaiting HR review. Returns how many were stored.</summary>
    /// <summary>Approves and activates all complete pending questions of the quiz; returns the number approved.</summary>
    Task<int> ApprovePendingQuestionsAsync(Guid quizId, CancellationToken cancellationToken = default);
    Task<int> AddPendingReviewQuestionsAsync(Guid quizId, IReadOnlyCollection<PdfQuestionReview> reviews, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<QuizAttemptAdminView>> GetAttemptsForQuizAsync(Guid quizId, CancellationToken cancellationToken = default);
    Task<Quiz> CreateAsync(Guid jobId, string title, string? description, int timeLimitMinutes, decimal passingPercentage, int maximumAttempts, bool shuffleQuestions, bool shuffleOptions, bool showResultsImmediately, string? instructions, DateTime? availableFromUtc, DateTime? availableUntilUtc, CancellationToken cancellationToken = default);
    Task UpdateAsync(Guid quizId, string title, string? description, int timeLimitMinutes, decimal passingPercentage, int maximumAttempts, bool isActive, bool shuffleQuestions, bool shuffleOptions, bool showResultsImmediately, string? instructions, DateTime? availableFromUtc, DateTime? availableUntilUtc, CancellationToken cancellationToken = default);
    /// <summary>Soft delete (archive). Refused while the quiz is used by a published job.</summary>
    Task<bool> DeleteAsync(Guid quizId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<QuestionManagementView>> GetQuestionsAsync(Guid quizId, CancellationToken cancellationToken = default);
    Task<Question> AddQuestionAsync(Guid quizId, QuizQuestionDraft draft, CancellationToken cancellationToken = default);
    Task UpdateQuestionAsync(Guid questionId, QuizQuestionDraft draft, CancellationToken cancellationToken = default);
    Task DuplicateQuestionAsync(Guid questionId, CancellationToken cancellationToken = default);
    Task<Quiz?> GetByJobAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task AddImportedQuestionsAsync(Guid quizId, IReadOnlyCollection<QuizImportRow> rows, CancellationToken cancellationToken = default);
    /// <summary>Deletes a question; one already answered by candidates is only deactivated. True = physically removed.</summary>
    Task<bool> DeleteQuestionAsync(Guid questionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<QuizAttemptAdminView>> GetAttemptsAsync(Guid jobId, CancellationToken cancellationToken = default);
}

// ---------- LMS ----------
public sealed record TrainingItem(TrainingModule Module, bool Completed, DateTime? CompletedUtc);

public interface ITrainingService
{
    Task<bool> HasAccessAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TrainingItem>> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<TrainingModule?> GetModuleAsync(Guid moduleId, CancellationToken cancellationToken = default);
    Task CompleteAsync(Guid userId, Guid moduleId, CancellationToken cancellationToken = default);
}

// ---------- notifications + dashboards ----------
public interface INotificationService
{
    Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Notification>> GetRecentAsync(Guid userId, int take, CancellationToken cancellationToken = default);
    Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed record DashboardSummary(int TotalJobs, int OpenJobs, int TotalCandidates, int TotalApplications, int ActiveApplications,
    int PendingTaReview, int UpcomingInterviews, int OffersOutstanding, int Hired, int NotQualified, int Rejected);
public sealed record FunnelStep(int Step, string Name, int Count);

public interface IDashboardService
{
    Task<DashboardSummary> GetSummaryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FunnelStep>> GetFunnelAsync(CancellationToken cancellationToken = default);
}

/// <summary>Sends transactional email (password reset, confirmation, candidate status updates).</summary>
public interface IAppEmailSender
{
    Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default);
}

public sealed record AiSettingsView(bool Enabled, string Model, bool HasApiKey, string KeySource, string DefaultSource);
public sealed record AiSettingsUpdate(bool Enabled, string Model, string? ApiKey, bool ClearApiKey);
public sealed record AiTestResult(bool Success, string Message, decimal? Score, long ElapsedMilliseconds);

/// <summary>Reads and changes how CVs are scored (local matcher or AI) from the admin UI.</summary>
public interface IAiSettingsService
{
    Task<AiSettingsView> GetAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AiSettingsUpdate update, CancellationToken cancellationToken = default);
    /// <summary>Scores a built-in sample CV with the saved settings so an administrator can verify the key and model.</summary>
    Task<AiTestResult> TestAsync(CancellationToken cancellationToken = default);
}

/// <summary>Asks for a CV to be scored in the background so the candidate's request never waits for the AI provider.</summary>
public interface IEvaluationQueue
{
    void Enqueue(Guid applicationId);
}
