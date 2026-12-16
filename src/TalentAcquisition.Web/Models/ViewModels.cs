using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Models;

public sealed class RegisterRequest
{
    [Required, StringLength(200)] public string DisplayName { get; set; } = string.Empty;
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), MinLength(12)] public string Password { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), Compare(nameof(Password))] public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>Quiz summary used by the job form's quiz picker (rendered as JSON for the client-side picker).</summary>
public sealed record QuizChoice(Guid Id, string Title, string? Description, int QuestionCount, int TimeLimitMinutes, string State);

public sealed class JobWorkflowModel
{
    public JobOpening Job { get; init; } = null!;
    public IReadOnlyList<QuizManagementView> AvailableQuizzes { get; init; } = [];
    public List<Guid> SelectedQuizIds { get; set; } = [];
}

public sealed class ForgotPasswordRequest
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required] public string Code { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), MinLength(12)] public string Password { get; set; } = string.Empty;
    [Required, DataType(DataType.Password), Compare(nameof(Password))] public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required, DataType(DataType.Password)] public string Password { get; set; } = string.Empty;
    public bool RememberMe { get; set; }
    public string? ReturnUrl { get; set; }
}

public sealed class JobForm
{
    public Guid Id { get; set; }
    /// <summary>Version of the job when the form was opened (base64 rowversion). A save based on an older version is rejected.</summary>
    public string? RowVersion { get; set; }
    /// <summary>"" = follow the system setting, "true" = always AI, "false" = always the local matcher.</summary>
    public string AiScoring { get; set; } = string.Empty;
    [Required, StringLength(200)] public string Title { get; set; } = string.Empty;
    [Required, StringLength(150)] public string Department { get; set; } = string.Empty;
    [Required] public string Description { get; set; } = string.Empty;
    [Required] public string Responsibilities { get; set; } = string.Empty;
    [Required, Display(Name = "Eligibility criteria")] public string EligibilityCriteria { get; set; } = string.Empty;
    [Required, StringLength(1000), Display(Name = "Required skills (comma separated)")] public string RequiredSkills { get; set; } = string.Empty;
    [Required, Display(Name = "Employment type")] public string EmploymentType { get; set; } = "Full-time";
    [Required, StringLength(200)] public string Location { get; set; } = string.Empty;
    [Range(1, 500), Display(Name = "Vacancies")] public int VacancyCount { get; set; } = 1;
    [DataType(DataType.Date), Display(Name = "Closing date")] public DateTime? ClosingDate { get; set; }
    [Range(0, 100), Display(Name = "Minimum AI match score (%)")] public decimal MinMatchScore { get; set; } = 50;
    [Required, StringLength(1000), Display(Name = "Video instruction for candidates")] public string VideoPrompt { get; set; } = "Please introduce yourself and tell us why you are a good fit for this role.";
    public List<Guid> SelectedQuizIds { get; set; } = [];
    /// <summary>Published quizzes that can be newly assigned.</summary>
    public IReadOnlyList<QuizChoice> AvailableQuizzes { get; set; } = [];
    /// <summary>Quizzes currently selected for the job (may include drafts/archived ones that were assigned earlier, so they can be removed).</summary>
    public IReadOnlyList<QuizChoice> SelectedQuizzes { get; set; } = [];
    public bool CanCreateQuizzes { get; set; }

    public static JobForm From(JobOpening j) => new()
    {
        Id = j.Id, AiScoring = j.UseAiScoring is null ? string.Empty : j.UseAiScoring.Value ? "true" : "false", RowVersion = j.RowVersion is { Length: > 0 } ? Convert.ToBase64String(j.RowVersion) : null, Title = j.Title, Department = j.Department, Description = j.Description, Responsibilities = j.Responsibilities,
        EligibilityCriteria = j.EligibilityCriteria, RequiredSkills = j.RequiredSkills, EmploymentType = j.EmploymentType, Location = j.Location,
        VacancyCount = j.VacancyCount, ClosingDate = j.ClosingUtc?.ToLocalTime().Date, MinMatchScore = j.MinMatchScore, VideoPrompt = j.VideoPrompt
        , SelectedQuizIds = j.Quizzes.Where(q => !q.IsArchived).Select(q => q.Id).ToList()
    };

    private static byte[]? TryDecodeVersion(string? value)
    {
        try { return string.IsNullOrWhiteSpace(value) ? null : Convert.FromBase64String(value); }
        catch (FormatException) { return null; }
    }

    public JobOpening ToEntity() => new()
    {
        Id = Id == Guid.Empty ? Guid.NewGuid() : Id, RowVersion = TryDecodeVersion(RowVersion), Title = Title.Trim(), Department = Department.Trim(), Description = Description, Responsibilities = Responsibilities,
        EligibilityCriteria = EligibilityCriteria, RequiredSkills = RequiredSkills.Trim(), EmploymentType = EmploymentType, Location = Location.Trim(),
        VacancyCount = VacancyCount, UseAiScoring = AiScoring == "true" ? true : AiScoring == "false" ? false : null, MinMatchScore = MinMatchScore, VideoPrompt = VideoPrompt.Trim(),
        ClosingUtc = ClosingDate.HasValue ? DateTime.SpecifyKind(ClosingDate.Value.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Local).ToUniversalTime() : null
    };
}

public sealed class UnavailableJobModel
{
    public Guid JobId { get; init; }
    public string Message { get; init; } = "This position is no longer accepting applications. The role may have been filled, the recruitment process may have been completed, or the job may have been withdrawn by the recruitment team.";
}

public sealed class ApplyRequest
{
    public Guid JobId { get; set; }
    public JobOpening? Job { get; set; }
    [StringLength(4000)] public string? CoverLetter { get; set; }
    [StringLength(4000)] public string? AdditionalInformation { get; set; }
    public IFormFile? Resume { get; set; }
    /// <summary>The candidate must accept the privacy notice before the CV and personal data are processed.</summary>
    public bool Consent { get; set; }
}

/// <summary>Wizard step 1 (create) and details editing: everything the administrator enters before adding questions.</summary>
public sealed class QuizDetailsForm
{
    public Guid QuizId { get; set; }
    [Required, StringLength(200), Display(Name = "Quiz title")] public string Title { get; set; } = string.Empty;
    [StringLength(2000), Display(Name = "Description")] public string? Description { get; set; }
    [StringLength(4000)] public string? Instructions { get; set; }
    [Range(0, 240), Display(Name = "Duration (minutes, 0 = no limit)")] public int TimeLimitMinutes { get; set; } = 30;
    [Range(1, 100), Display(Name = "Passing score (%)")] public decimal PassingPercentage { get; set; } = 60;
    [Range(1, 20), Display(Name = "Maximum attempts")] public int MaximumAttempts { get; set; } = 1;
    [Range(0, 100), Display(Name = "Focus-loss warning threshold")] public int FocusWarningThreshold { get; set; } = 3;
    [Display(Name = "Shuffle question order")] public bool ShuffleQuestions { get; set; }
    [Display(Name = "Shuffle answer options")] public bool ShuffleOptions { get; set; }
    [Display(Name = "Show results immediately")] public bool ShowResultsImmediately { get; set; } = true;
    [DataType(DataType.DateTime), Display(Name = "Available from")] public DateTime? AvailableFromUtc { get; set; }
    [DataType(DataType.DateTime), Display(Name = "Available until")] public DateTime? AvailableUntilUtc { get; set; }
    /// <summary>Local URL to return to when the wizard finishes (e.g. the job form the quiz was started from).</summary>
    public string? ReturnUrl { get; set; }

    public QuizDetails ToDetails() => new(Title, Description, Instructions, TimeLimitMinutes, PassingPercentage, MaximumAttempts, ShuffleQuestions, ShuffleOptions, ShowResultsImmediately, FocusWarningThreshold, AvailableFromUtc, AvailableUntilUtc);

    public static QuizDetailsForm From(Quiz q, string? returnUrl) => new()
    {
        QuizId = q.Id, Title = q.Title, Description = q.Description, Instructions = q.Instructions, TimeLimitMinutes = q.TimeLimitMinutes, PassingPercentage = q.PassingPercentage,
        MaximumAttempts = q.MaximumAttempts, FocusWarningThreshold = q.FocusWarningThreshold, ShuffleQuestions = q.ShuffleQuestions, ShuffleOptions = q.ShuffleOptions,
        ShowResultsImmediately = q.ShowResultsImmediately, AvailableFromUtc = q.AvailableFromUtc, AvailableUntilUtc = q.AvailableUntilUtc, ReturnUrl = returnUrl
    };
}

public sealed class QuizQuestionForm
{
    public Guid QuizId { get; set; }
    public Guid QuestionId { get; set; }
    [Required, StringLength(1000), Display(Name = "Question text")] public string Text { get; set; } = string.Empty;
    [Required] public string Type { get; set; } = "SingleChoice";
    /// <summary>Option A..D (blank trailing options are ignored).</summary>
    public string[] Options { get; set; } = ["", "", "", ""];
    /// <summary>Indexes of the correct options (0 = A).</summary>
    public int[] CorrectOptions { get; set; } = [];
    [StringLength(2000)] public string? Explanation { get; set; }
    [StringLength(150)] public string? Category { get; set; }
    public string Difficulty { get; set; } = "Medium";
    [Range(0.01, 1000), Display(Name = "Marks")] public decimal Marks { get; set; } = 1;
    public bool IsActive { get; set; } = true;
    public bool IsApproved { get; set; } = true;
    public string? ReturnUrl { get; set; }
    /// <summary>When true the editor stays open for the next question after saving.</summary>
    public bool AddAnother { get; set; }

    public static QuizQuestionForm From(Question q, string? returnUrl)
    {
        var options = new List<string>();
        try { options = System.Text.Json.JsonSerializer.Deserialize<List<string>>(q.OptionsJson) ?? []; } catch (System.Text.Json.JsonException) { }
        var correct = new List<int>();
        try { correct = System.Text.Json.JsonSerializer.Deserialize<List<int>>(q.CorrectOptionIndicesJson) ?? []; } catch (System.Text.Json.JsonException) { }
        if (correct.Count == 0) correct.Add(q.CorrectOptionIndex);
        while (options.Count < 4) options.Add(string.Empty);
        return new QuizQuestionForm
        {
            QuizId = q.QuizId, QuestionId = q.Id, Text = q.Text, Type = q.QuestionType, Options = options.ToArray(), CorrectOptions = correct.ToArray(), Explanation = q.Explanation,
            Category = q.Category, Difficulty = q.Difficulty, Marks = q.Marks, IsActive = q.IsActive, IsApproved = q.IsApproved, ReturnUrl = returnUrl
        };
    }
}

public sealed class QuizEditorModel
{
    public Quiz Quiz { get; init; } = null!;
    public QuizState State { get; init; }
    public QuizQuestionForm Form { get; init; } = new();
    public IReadOnlyList<string> PublishIssues { get; init; } = [];
    public string? ReturnUrl { get; init; }
    public bool Editable => State != QuizState.Archived;
}

public sealed record QuizListModel(IReadOnlyList<QuizManagementView> Items, string Filter, string? Search, int PublishedCount, int DraftCount);

public sealed class QuizImportRequest
{
    public Guid QuizId { get; set; }
    public string? ReturnUrl { get; set; }
    public IFormFile? File { get; set; }
}

public sealed class PdfQuizImportRequest
{
    public Guid QuizId { get; set; }
    public string? ReturnUrl { get; set; }
    public IFormFile? File { get; set; }
}

public sealed class OfferForm
{
    public Guid ApplicationId { get; set; }
    public string CandidateName { get; set; } = string.Empty;
    [Required, StringLength(200), Display(Name = "Position title")] public string PositionTitle { get; set; } = string.Empty;
    [Required, DataType(DataType.Date), Display(Name = "Start date")] public DateTime StartDate { get; set; } = DateTime.Today.AddDays(30);
    [Required, StringLength(500), Display(Name = "Compensation (e.g. PKR 250,000 per month)")] public string Compensation { get; set; } = string.Empty;
    [StringLength(4000), Display(Name = "Additional terms")] public string? AdditionalTerms { get; set; }
    [Range(1, 30), Display(Name = "Offer valid for (days)")] public int ValidDays { get; set; } = 7;
}

/// <summary>An application plus where it sits on the 13-step flow; used by the staff and candidate detail pages.</summary>
public sealed class ApplicationPageModel
{
    public JobApplication Application { get; init; } = null!;
    public PipelineState Pipeline { get; init; } = new(0, null);

    public static ApplicationPageModel From(JobApplication app) => new()
    {
        Application = app,
        Pipeline = TalentAcquisition.Core.Pipeline.Resolve(app.Status, app.StatusHistory.OrderBy(h => h.ChangedUtc).Select(h => h.Status))
    };
}

public sealed record CandidateDashboardModel(IReadOnlyList<ApplicationListItem> CurrentApplications, IReadOnlyList<ApplicationListItem> HistoryApplications, IReadOnlyList<Notification> Notifications, bool HasLearning, IReadOnlyList<string> Warnings);
public sealed record CandidateApplicationsModel(IReadOnlyList<ApplicationListItem> CurrentApplications, IReadOnlyList<ApplicationListItem> HistoryApplications);
public sealed record AdminDashboardModel(DashboardSummary Summary, IReadOnlyList<FunnelStep> Funnel, IReadOnlyList<ApplicationListItem> Queue);
public sealed record ApplicationListModel(IReadOnlyList<ApplicationListItem> Items, IReadOnlyList<JobOpening> Jobs, Guid? JobId, ApplicationStatus? Status, string? Search, bool MyQueue);
public sealed record LearningModel(IReadOnlyList<TrainingItem> Items, string? ExternalLmsUrl);

public sealed class StaffUserForm
{
    [Required, StringLength(200), Display(Name = "Full name")] public string DisplayName { get; set; } = string.Empty;
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    [Required] public string Role { get; set; } = AppRoles.HrDepartment;
    [StringLength(150), Display(Name = "Department (required for Hiring Department)")] public string? Department { get; set; }
    [Required, DataType(DataType.Password), MinLength(12), Display(Name = "Temporary password")] public string Password { get; set; } = string.Empty;
}

public sealed record UserRow(ApplicationUser User, IReadOnlyList<string> Roles, bool IsLocked);

public sealed class UserRoleForm
{
    public Guid Id { get; set; }
    [Required] public string Role { get; set; } = string.Empty;
    [StringLength(150)] public string? Department { get; set; }
}
