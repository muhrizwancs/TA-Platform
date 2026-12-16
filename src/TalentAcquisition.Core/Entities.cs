using Microsoft.AspNetCore.Identity;

namespace TalentAcquisition.Core;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    /// <summary>For HiringDepartment users: the department whose jobs they may see.</summary>
    public string? Department { get; set; }
    public string? Address { get; set; }
    public string? Bio { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
    public DateTime? DeletedUtc { get; set; }
    public ICollection<JobApplication> Applications { get; set; } = [];
}

// ---------- Step 1: job opening ----------
public sealed class JobOpening : Entity
{
    public string Title { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Responsibilities { get; set; } = string.Empty;
    public string EligibilityCriteria { get; set; } = string.Empty;
    /// <summary>Comma separated list, used by the AI resume evaluation.</summary>
    public string RequiredSkills { get; set; } = string.Empty;
    public string EmploymentType { get; set; } = "Full-time";
    public string Location { get; set; } = string.Empty;
    public int VacancyCount { get; set; } = 1;
    /// <summary>CV scoring mode for this job: null = follow the system AI setting, true = always use AI, false = always use the local matcher.</summary>
    public bool? UseAiScoring { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Draft;
    public DateTime? PublishedUtc { get; set; }
    public DateTime? ClosingUtc { get; set; }
    /// <summary>Minimum AI match score (0-100) to proceed from step 4 to the quiz.</summary>
    public decimal MinMatchScore { get; set; } = 50;
    /// <summary>Step 6: question/instruction the candidate answers in the video (set by management).</summary>
    public string VideoPrompt { get; set; } = "Please introduce yourself and tell us why you are a good fit for this role.";
    public ICollection<JobApplication> Applications { get; set; } = [];
    /// <summary>Optimistic concurrency token (SQL Server rowversion): a save based on stale data is rejected instead of silently overwriting.</summary>
    public byte[]? RowVersion { get; set; }
    /// <summary>Quizzes assigned to this job (many-to-many through <see cref="JobQuizAssignment"/>).</summary>
    public ICollection<Quiz> Quizzes { get; set; } = [];
    public ICollection<JobQuizAssignment> QuizAssignments { get; set; } = [];
}

public sealed class JobApplication : Entity
{
    public Guid JobOpeningId { get; set; }
    public JobOpening JobOpening { get; set; } = null!;
    public Guid CandidateId { get; set; }
    public ApplicationUser Candidate { get; set; } = null!;
    public ApplicationStatus Status { get; set; } = ApplicationStatus.Submitted;
    public DateTime AppliedUtc { get; set; } = DateTime.UtcNow;
    public string? CoverLetter { get; set; }
    public string? AdditionalInformation { get; set; }
    /// <summary>When the candidate accepted the privacy notice while applying.</summary>
    public DateTime? ConsentGivenUtc { get; set; }
    /// <summary>Optimistic concurrency token (SQL Server rowversion): a save based on stale data is rejected instead of silently overwriting.</summary>
    public byte[]? RowVersion { get; set; }
    public ICollection<ApplicationStatusHistory> StatusHistory { get; set; } = [];
    public ICollection<ApplicationNote> Notes { get; set; } = [];
    public Resume? Resume { get; set; }
    public ICollection<QuizAttempt> QuizAttempts { get; set; } = [];
    public ICollection<VideoSubmission> VideoSubmissions { get; set; } = [];
    public ICollection<Interview> Interviews { get; set; } = [];
    public ICollection<HiringApproval> HiringApprovals { get; set; } = [];
    public Offer? Offer { get; set; }
    public LmsAccess? LmsAccess { get; set; }
}

public sealed class ApplicationStatusHistory : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public ApplicationStatus Status { get; set; }
    public Guid? ChangedById { get; set; }
    public ApplicationUser? ChangedBy { get; set; }
    public string? Comment { get; set; }
    public DateTime ChangedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ApplicationNote : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public Guid AuthorId { get; set; }
    public ApplicationUser Author { get; set; } = null!;
    public string Body { get; set; } = string.Empty;
}

// ---------- Step 3/4: resume + AI evaluation ----------
public sealed class Resume : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public ResumeEvaluation? Evaluation { get; set; }
}

public sealed class ResumeEvaluation : Entity
{
    public Guid ResumeId { get; set; }
    public Resume Resume { get; set; } = null!;
    public EvaluationStatus Status { get; set; } = EvaluationStatus.Pending;
    public decimal? MatchScore { get; set; }
    public bool? Passed { get; set; }
    public string? Summary { get; set; }
    public string? MatchedSkillsJson { get; set; }
    public string? MissingSkillsJson { get; set; }
    public string? ProviderName { get; set; }
    public DateTime? EvaluatedUtc { get; set; }
}

// ---------- Step 5: quiz ----------
public sealed class Quiz : Entity
{
    /// <summary>
    /// Optional "origin" job. Quizzes created in the Quizzes module are reusable and have no owner;
    /// quizzes created before the reusable-quiz redesign keep their original job here (and are also
    /// back-filled into <see cref="JobAssignments"/> by migration).
    /// </summary>
    public Guid? JobOpeningId { get; set; }
    public JobOpening? JobOpening { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Instructions { get; set; }
    public decimal PassingPercentage { get; set; } = 60;
    /// <summary>0 = no time limit.</summary>
    public int TimeLimitMinutes { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsArchived { get; set; }
    public bool ShuffleQuestions { get; set; }
    public bool ShuffleOptions { get; set; }
    public int FocusWarningThreshold { get; set; } = 3;
    public int MaximumAttempts { get; set; } = 1;
    public bool ShowResultsImmediately { get; set; } = true;
    public DateTime? AvailableFromUtc { get; set; }
    public DateTime? AvailableUntilUtc { get; set; }
    public ICollection<Question> Questions { get; set; } = [];
    public ICollection<QuizAttempt> Attempts { get; set; } = [];
    public ICollection<JobQuizAssignment> JobAssignments { get; set; } = [];
    /// <summary>Optimistic concurrency token (SQL Server rowversion): a save based on stale data is rejected instead of silently overwriting.</summary>
    public byte[]? RowVersion { get; set; }
    public ICollection<JobOpening> AssignedJobs { get; set; } = [];

    /// <summary>
    /// Lifecycle: Archived (soft-deleted, kept for history) &gt; Published (active, has questions) &gt; Draft.
    /// Draft quizzes are never offered to candidates and cannot be assigned to jobs.
    /// </summary>
    public QuizState State(int usableQuestionCount) =>
        IsArchived ? QuizState.Archived
        : IsActive && usableQuestionCount > 0 ? QuizState.Published
        : QuizState.Draft;
}

/// <summary>Links a reusable quiz to a job opening. One quiz can serve many jobs; a job can have many quizzes.</summary>
public sealed class JobQuizAssignment : Entity
{
    public Guid JobOpeningId { get; set; }
    public JobOpening JobOpening { get; set; } = null!;
    public Guid QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;
    public int SortOrder { get; set; }
}

public sealed class Question : Entity
{
    public byte[]? RowVersion { get; set; }
    public Guid QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;
    public string Text { get; set; } = string.Empty;
    public string OptionsJson { get; set; } = "[]";
    public int CorrectOptionIndex { get; set; }
    public string QuestionType { get; set; } = "SingleChoice";
    public string CorrectOptionIndicesJson { get; set; } = "[]";
    public string? Explanation { get; set; }
    public decimal Marks { get; set; } = 1;
    public string? Category { get; set; }
    public string Difficulty { get; set; } = "Medium";
    public bool IsActive { get; set; } = true;
    public bool IsApproved { get; set; } = true;
    public int SortOrder { get; set; }
}

public sealed class QuizAttempt : Entity
{
    public Guid QuizId { get; set; }
    public Quiz Quiz { get; set; } = null!;
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DeadlineUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public decimal? ScorePercentage { get; set; }
    public bool? Passed { get; set; }
    public int CurrentQuestionIndex { get; set; }
    public string QuestionOrderJson { get; set; } = "[]";
    public string OptionOrderJson { get; set; } = "{}";
    public int FocusLossCount { get; set; }
    public DateTime? LastSavedUtc { get; set; }
    public ICollection<QuizAnswer> Answers { get; set; } = [];
}

public sealed class QuizAnswer : Entity
{
    public Guid QuizAttemptId { get; set; }
    public QuizAttempt QuizAttempt { get; set; } = null!;
    public Guid QuestionId { get; set; }
    public Question Question { get; set; } = null!;
    public int SelectedOptionIndex { get; set; }
    public string SelectedOptionIndicesJson { get; set; } = "[]";
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class QuizIntegrityEvent : Entity
{
    public Guid QuizAttemptId { get; set; }
    public QuizAttempt QuizAttempt { get; set; } = null!;
    public string EventType { get; set; } = string.Empty;
    public DateTime OccurredUtc { get; set; } = DateTime.UtcNow;
}

// ---------- Step 6/7: video + review ----------
public sealed class VideoSubmission : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public int DurationSeconds { get; set; }
    public ICollection<VideoReview> Reviews { get; set; } = [];
}

public sealed class VideoReview : Entity
{
    public Guid VideoSubmissionId { get; set; }
    public VideoSubmission VideoSubmission { get; set; } = null!;
    public Guid ReviewerId { get; set; }
    public ApplicationUser Reviewer { get; set; } = null!;
    public VideoReviewDecision Decision { get; set; } = VideoReviewDecision.Pending;
    public string? Comments { get; set; }
    public DateTime ReviewedUtc { get; set; } = DateTime.UtcNow;
}

// ---------- Steps 8, 9: interviews ----------
public sealed class Interview : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public InterviewType Type { get; set; }
    public InterviewMode Mode { get; set; } = InterviewMode.Virtual;
    public InterviewStatus Status { get; set; } = InterviewStatus.Scheduled;
    public DateTime ScheduledUtc { get; set; }
    /// <summary>Meeting link (virtual) or address / room (physical).</summary>
    public string? MeetingDetails { get; set; }
    public Guid? ScheduledById { get; set; }
    public ApplicationUser? ScheduledBy { get; set; }
    public ICollection<InterviewFeedback> Feedback { get; set; } = [];
}

public sealed class InterviewFeedback : Entity
{
    public Guid InterviewId { get; set; }
    public Interview Interview { get; set; } = null!;
    public Guid ReviewerId { get; set; }
    public ApplicationUser Reviewer { get; set; } = null!;
    public int Rating { get; set; }
    public string Comments { get; set; } = string.Empty;
    public bool RecommendSelection { get; set; }
}

// ---------- Step 10: final approval, 11: LMS, 12: offer ----------
public sealed class HiringApproval : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public Guid ApproverId { get; set; }
    public ApplicationUser Approver { get; set; } = null!;
    public ApprovalDecision Decision { get; set; } = ApprovalDecision.Pending;
    public string? Comments { get; set; }
    public DateTime? DecidedUtc { get; set; }
}

public sealed class LmsAccess : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    /// <summary>Optional external LMS address; empty = use the built-in learning portal only.</summary>
    public string ExternalUrl { get; set; } = string.Empty;
    public DateTime AuthorizedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedUtc { get; set; }
}

public sealed class Offer : Entity
{
    public Guid JobApplicationId { get; set; }
    public JobApplication JobApplication { get; set; } = null!;
    public string PositionTitle { get; set; } = string.Empty;
    public DateTime StartDate { get; set; }
    public string Compensation { get; set; } = string.Empty;
    public string? AdditionalTerms { get; set; }
    public Guid IssuedById { get; set; }
    public ApplicationUser IssuedBy { get; set; } = null!;
    public DateTime IssuedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresUtc { get; set; }
    public OfferStatus Status { get; set; } = OfferStatus.Issued;
    public DateTime? RespondedUtc { get; set; }
}

// ---------- Step 11/13: built-in LMS ----------
public sealed class TrainingModule : Entity
{
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "Onboarding";
    public string Description { get; set; } = string.Empty;
    /// <summary>Plain-text lesson content (paragraphs separated by blank lines).</summary>
    public string Body { get; set; } = string.Empty;
    public int DurationMinutes { get; set; } = 10;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class TrainingProgress : Entity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public Guid TrainingModuleId { get; set; }
    public TrainingModule TrainingModule { get; set; } = null!;
    public DateTime CompletedUtc { get; set; } = DateTime.UtcNow;
}

// ---------- cross-cutting ----------
public sealed class Notification : Entity
{
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? LinkUrl { get; set; }
    public DateTime? ReadUtc { get; set; }
    /// <summary>Set when the notification was delivered by email (or deliberately skipped).</summary>
    public DateTime? EmailSentUtc { get; set; }
    public int EmailAttempts { get; set; }
}

public sealed class AuditLog : Entity
{
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityName { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? DetailsJson { get; set; }
}

/// <summary>Small key/value store for settings edited in the UI (for example AI scoring). Secrets are stored encrypted.</summary>
public sealed class SystemSetting : Entity
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}
