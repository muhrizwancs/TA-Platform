using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

public sealed class QuizService(ApplicationDbContext db) : IQuizService
{
    private const int MaxOptions = 6;

    // ------------------------------------------------------------------ listing
    public Task<IReadOnlyList<QuizManagementView>> GetAllAsync(CancellationToken cancellationToken = default)
        => GetListAsync(null, null, cancellationToken);

    public async Task<IReadOnlyList<QuizManagementView>> GetPublishedAsync(CancellationToken cancellationToken = default)
        => await GetListAsync(QuizState.Published, null, cancellationToken);

    public async Task<IReadOnlyList<QuizManagementView>> GetListAsync(QuizState? state, string? search, CancellationToken cancellationToken = default)
    {
        // Archived (soft-deleted) quizzes never appear in the normal listings; their attempts stay reachable through history.
        var query = db.Quizzes.AsNoTracking().Where(x => !x.IsArchived);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(x => x.Title.Contains(search) || (x.Description != null && x.Description.Contains(search)));

        var rows = await query
            .OrderByDescending(x => x.UpdatedUtc ?? x.CreatedUtc)
            .Select(x => new
            {
                x.Id, x.JobOpeningId,
                JobTitle = x.JobOpening != null ? x.JobOpening.Title : null,
                x.Title, x.Description, x.PassingPercentage, x.TimeLimitMinutes, x.MaximumAttempts, x.IsActive, x.IsArchived, x.ShowResultsImmediately,
                Usable = x.Questions.Count(q => q.IsActive && q.IsApproved),
                Marks = x.Questions.Where(q => q.IsActive && q.IsApproved).Sum(q => (decimal?)q.Marks) ?? 0m,
                x.CreatedUtc,
                Jobs = x.JobAssignments.Count,
                Attempts = x.Attempts.Count
            })
            .ToListAsync(cancellationToken);

        var views = rows.Select(r =>
        {
            var quizState = r.IsArchived ? QuizState.Archived : r.IsActive && r.Usable > 0 ? QuizState.Published : QuizState.Draft;
            return new QuizManagementView(r.Id, r.JobOpeningId, r.JobTitle, r.Title, r.Description, r.PassingPercentage, r.TimeLimitMinutes, r.MaximumAttempts,
                r.IsActive, r.ShowResultsImmediately, r.Usable, r.Marks, r.CreatedUtc, quizState, r.Jobs, r.Attempts);
        });
        if (state.HasValue) views = views.Where(v => v.State == state.Value);
        return views.ToList();
    }

    public async Task<Quiz?> GetAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions).SingleOrDefaultAsync(q => q.Id == quizId, cancellationToken);
        if (quiz is not null) quiz.Questions = quiz.Questions.OrderBy(q => q.SortOrder).ThenBy(q => q.CreatedUtc).ToList();   // detached entity: safe to reorder
        return quiz;
    }

    // ------------------------------------------------------------------ create / update
    public async Task<Quiz> CreateDraftAsync(QuizDetails details, CancellationToken cancellationToken = default)
    {
        ValidateDetails(details);
        var quiz = new Quiz { IsActive = false };   // Draft until explicitly published
        Apply(quiz, details);
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync(cancellationToken);
        return quiz;
    }

    /// <summary>Compatibility overload: creates a draft quiz remembered as originating from <paramref name="jobId"/>.</summary>
    public async Task<Quiz> CreateAsync(Guid jobId, string title, string? description, int timeLimitMinutes, decimal passingPercentage, int maximumAttempts, bool shuffleQuestions, bool shuffleOptions, bool showResultsImmediately, string? instructions, DateTime? availableFromUtc, DateTime? availableUntilUtc, CancellationToken cancellationToken = default)
    {
        var details = new QuizDetails(title, description, instructions, timeLimitMinutes, passingPercentage, maximumAttempts, shuffleQuestions, shuffleOptions, showResultsImmediately, 3, availableFromUtc, availableUntilUtc);
        ValidateDetails(details);
        if (!await db.JobOpenings.AnyAsync(x => x.Id == jobId, cancellationToken)) throw new KeyNotFoundException("Job not found.");
        var quiz = new Quiz { JobOpeningId = jobId, IsActive = false };
        Apply(quiz, details);
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync(cancellationToken);
        return quiz;
    }

    public async Task UpdateDetailsAsync(Guid quizId, QuizDetails details, CancellationToken cancellationToken = default)
    {
        ValidateDetails(details);
        var quiz = await db.Quizzes.SingleOrDefaultAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken) ?? throw new KeyNotFoundException("Quiz not found.");
        Apply(quiz, details);
        quiz.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Guid quizId, string title, string? description, int timeLimitMinutes, decimal passingPercentage, int maximumAttempts, bool isActive, bool shuffleQuestions, bool shuffleOptions, bool showResultsImmediately, string? instructions, DateTime? availableFromUtc, DateTime? availableUntilUtc, CancellationToken cancellationToken = default)
    {
        var quiz = await db.Quizzes.SingleOrDefaultAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken) ?? throw new KeyNotFoundException("Quiz not found.");
        var details = new QuizDetails(title, description, instructions, timeLimitMinutes, passingPercentage, maximumAttempts, shuffleQuestions, shuffleOptions, showResultsImmediately, quiz.FocusWarningThreshold, availableFromUtc, availableUntilUtc);
        ValidateDetails(details);
        Apply(quiz, details);
        if (isActive && !quiz.IsActive) { var issues = await IssuesAsync(quizId, cancellationToken); if (issues.Count > 0) throw new InvalidOperationException(string.Join(" ", issues)); }
        quiz.IsActive = isActive;
        quiz.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ publish lifecycle
    public Task<IReadOnlyList<string>> GetPublishIssuesAsync(Guid quizId, CancellationToken cancellationToken = default) => IssuesAsync(quizId, cancellationToken);

    public async Task PublishAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var issues = await IssuesAsync(quizId, cancellationToken);
        if (issues.Count > 0) throw new InvalidOperationException(string.Join(" ", issues));
        var quiz = await db.Quizzes.SingleAsync(x => x.Id == quizId, cancellationToken);
        quiz.IsActive = true;
        quiz.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnpublishAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var quiz = await db.Quizzes.SingleOrDefaultAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken) ?? throw new KeyNotFoundException("Quiz not found.");
        var liveJobs = await LiveJobTitlesAsync(quizId, cancellationToken);
        if (liveJobs.Count > 0) throw new InvalidOperationException($"This quiz is used by published job(s): {string.Join(", ", liveJobs)}. Remove it from those jobs (or unpublish them) first.");
        quiz.IsActive = false;
        quiz.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<string>> IssuesAsync(Guid quizId, CancellationToken cancellationToken)
    {
        var quiz = await db.Quizzes.AsNoTracking().Include(q => q.Questions).SingleOrDefaultAsync(q => q.Id == quizId, cancellationToken) ?? throw new KeyNotFoundException("Quiz not found.");
        var issues = new List<string>();
        if (quiz.IsArchived) { issues.Add("An archived quiz cannot be published."); return issues; }
        if (string.IsNullOrWhiteSpace(quiz.Title)) issues.Add("The quiz needs a title.");
        var usable = quiz.Questions.Where(q => q.IsActive && q.IsApproved).OrderBy(q => q.SortOrder).ToList();
        if (usable.Count == 0) issues.Add("Add at least one active, approved question before publishing.");
        foreach (var question in usable)
        {
            var options = ParseOptions(question.OptionsJson);
            var correct = ParseIndices(question.CorrectOptionIndicesJson, question.CorrectOptionIndex);
            if (options.Count < 2 || correct.Count == 0 || correct.Any(i => i < 0 || i >= options.Count))
                issues.Add($"Question {question.SortOrder} (\"{Shorten(question.Text)}\") needs at least two options and a valid correct answer.");
        }
        return issues;
    }

    private async Task<List<string>> LiveJobTitlesAsync(Guid quizId, CancellationToken cancellationToken)
        => await db.JobQuizAssignments.Where(a => a.QuizId == quizId && a.JobOpening.Status == JobStatus.Published).Select(a => a.JobOpening.Title).Distinct().ToListAsync(cancellationToken);

    // ------------------------------------------------------------------ soft delete
    /// <summary>Soft delete: the quiz is archived (hidden from listings) and everything it produced is preserved. Always returns true.</summary>
    public async Task<bool> DeleteAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var quiz = await db.Quizzes.SingleOrDefaultAsync(x => x.Id == quizId, cancellationToken) ?? throw new KeyNotFoundException("Quiz not found.");
        if (quiz.IsArchived) return true;
        var liveJobs = await LiveJobTitlesAsync(quizId, cancellationToken);
        if (liveJobs.Count > 0) throw new InvalidOperationException($"This quiz is used by published job(s): {string.Join(", ", liveJobs)}. Remove it from those jobs first.");
        quiz.IsActive = false;
        quiz.IsArchived = true;
        quiz.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    // ------------------------------------------------------------------ questions
    public async Task<IReadOnlyList<QuestionManagementView>> GetQuestionsAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var rows = await db.Questions.AsNoTracking().Where(x => x.QuizId == quizId).OrderBy(x => x.SortOrder).ToListAsync(cancellationToken);
        return rows.Select(x => new QuestionManagementView(x.Id, x.QuizId, x.Text, x.QuestionType, ParseOptions(x.OptionsJson), ParseIndices(x.CorrectOptionIndicesJson, x.CorrectOptionIndex), x.Explanation, x.Category, x.Difficulty, x.Marks, x.SortOrder, x.IsActive, x.IsApproved)).ToList();
    }

    public async Task<Question> AddQuestionAsync(Guid quizId, QuizQuestionDraft draft, CancellationToken cancellationToken = default)
    {
        draft = NormalizeAndValidate(draft);
        if (!await db.Quizzes.AnyAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken)) throw new KeyNotFoundException("Quiz not found.");
        var next = (await db.Questions.Where(x => x.QuizId == quizId).MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 1;
        var question = CreateQuestion(quizId, draft, next);
        db.Questions.Add(question);
        await TouchQuizAsync(quizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return question;
    }

    public async Task UpdateQuestionAsync(Guid questionId, QuizQuestionDraft draft, CancellationToken cancellationToken = default)
    {
        draft = NormalizeAndValidate(draft);
        var question = await db.Questions.SingleOrDefaultAsync(x => x.Id == questionId, cancellationToken) ?? throw new KeyNotFoundException("Question not found.");
        question.Text = draft.Text.Trim(); question.QuestionType = draft.Type; question.OptionsJson = JsonSerializer.Serialize(draft.Options);
        question.CorrectOptionIndex = draft.CorrectOptions[0]; question.CorrectOptionIndicesJson = JsonSerializer.Serialize(draft.CorrectOptions);
        question.Explanation = draft.Explanation?.Trim(); question.Category = draft.Category?.Trim(); question.Difficulty = draft.Difficulty; question.Marks = draft.Marks;
        question.IsActive = draft.IsActive; question.IsApproved = draft.IsApproved; question.UpdatedUtc = DateTime.UtcNow;
        await TouchQuizAsync(question.QuizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DuplicateQuestionAsync(Guid questionId, CancellationToken cancellationToken = default)
    {
        var source = await db.Questions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == questionId, cancellationToken) ?? throw new KeyNotFoundException("Question not found.");
        var next = (await db.Questions.Where(x => x.QuizId == source.QuizId).MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 1;
        db.Questions.Add(new Question { QuizId = source.QuizId, Text = source.Text, OptionsJson = source.OptionsJson, CorrectOptionIndex = source.CorrectOptionIndex, QuestionType = source.QuestionType, CorrectOptionIndicesJson = source.CorrectOptionIndicesJson, Explanation = source.Explanation, Category = source.Category, Difficulty = source.Difficulty, Marks = source.Marks, SortOrder = next, IsActive = false, IsApproved = false });
        await TouchQuizAsync(source.QuizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Removes a question. A question candidates already answered is only deactivated (history is preserved); returns true when it was physically removed.</summary>
    public async Task<bool> DeleteQuestionAsync(Guid questionId, CancellationToken cancellationToken = default)
    {
        var question = await db.Questions.SingleOrDefaultAsync(q => q.Id == questionId, cancellationToken) ?? throw new KeyNotFoundException("Question not found.");
        var quizId = question.QuizId;
        bool removed;
        if (await db.QuizAnswers.AnyAsync(a => a.QuestionId == questionId, cancellationToken))
        {
            question.IsActive = false;
            question.UpdatedUtc = DateTime.UtcNow;
            removed = false;
        }
        else
        {
            db.Questions.Remove(question);
            removed = true;
        }
        await TouchQuizAsync(quizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await NormalizeOrderAsync(quizId, cancellationToken);
        return removed;
    }

    public async Task MoveQuestionAsync(Guid questionId, int direction, CancellationToken cancellationToken = default)
    {
        var question = await db.Questions.AsNoTracking().SingleOrDefaultAsync(q => q.Id == questionId, cancellationToken) ?? throw new KeyNotFoundException("Question not found.");
        var ordered = await db.Questions.Where(q => q.QuizId == question.QuizId).OrderBy(q => q.SortOrder).ThenBy(q => q.CreatedUtc).ThenBy(q => q.Id).ToListAsync(cancellationToken);
        var index = ordered.FindIndex(q => q.Id == questionId);
        var target = index + Math.Sign(direction);
        if (index >= 0 && target >= 0 && target < ordered.Count) (ordered[index], ordered[target]) = (ordered[target], ordered[index]);
        for (var i = 0; i < ordered.Count; i++) ordered[i].SortOrder = i + 1;   // also repairs duplicate/gapped legacy sort orders
        await TouchQuizAsync(question.QuizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddImportedQuestionsAsync(Guid quizId, IReadOnlyCollection<QuizImportRow> rows, CancellationToken cancellationToken = default)
    {
        if (rows.Count == 0) throw new InvalidOperationException("The import contains no valid questions.");
        if (!await db.Quizzes.AnyAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken)) throw new KeyNotFoundException("Quiz not found.");
        var next = (await db.Questions.Where(x => x.QuizId == quizId).MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 1;
        foreach (var row in rows)
        {
            db.Questions.Add(new Question
            {
                QuizId = quizId, Text = row.Question.Trim(), QuestionType = row.Type,
                OptionsJson = JsonSerializer.Serialize(row.Options), CorrectOptionIndex = row.CorrectOptions[0],
                CorrectOptionIndicesJson = JsonSerializer.Serialize(row.CorrectOptions), Explanation = row.Explanation?.Trim(),
                Marks = row.Marks, Category = row.Category?.Trim(), SortOrder = next++
            });
        }
        await TouchQuizAsync(quizId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> AddPendingReviewQuestionsAsync(Guid quizId, IReadOnlyCollection<PdfQuestionReview> reviews, CancellationToken cancellationToken = default)
    {
        if (!await db.Quizzes.AnyAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken)) throw new KeyNotFoundException("Quiz not found.");
        var next = (await db.Questions.Where(x => x.QuizId == quizId).MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 1;
        var stored = 0;
        foreach (var review in reviews)
        {
            var options = review.Options.Select(o => o.Trim()).Where(o => o.Length > 0).ToList();
            if (string.IsNullOrWhiteSpace(review.Text) || options.Count is < 2 or > MaxOptions || review.CorrectOptions.Count == 0 || review.CorrectOptions.Any(i => i < 0 || i >= options.Count)) continue;
            var type = review.Type is "SingleChoice" or "MultipleChoice" or "TrueFalse" ? review.Type : review.CorrectOptions.Count > 1 ? "MultipleChoice" : "SingleChoice";
            if (type == "TrueFalse" && options.Count != 2) type = "SingleChoice";
            // Extracted content is never trusted: it stays inactive and unapproved until HR reviews and approves it in the editor.
            db.Questions.Add(new Question
            {
                QuizId = quizId, Text = review.Text.Trim().Length > 1000 ? review.Text.Trim()[..1000] : review.Text.Trim(), QuestionType = type, OptionsJson = JsonSerializer.Serialize(options),
                CorrectOptionIndex = review.CorrectOptions[0], CorrectOptionIndicesJson = JsonSerializer.Serialize(review.CorrectOptions.Distinct().OrderBy(i => i)),
                Explanation = review.Explanation?.Trim(), Marks = review.Marks > 0 ? review.Marks : 1, Difficulty = "Medium", SortOrder = next++, IsActive = false, IsApproved = false
            });
            stored++;
        }
        if (stored > 0) { await TouchQuizAsync(quizId, cancellationToken); await db.SaveChangesAsync(cancellationToken); }
        return stored;
    }

    /// <summary>Approves and activates every pending (extracted or duplicated) question that is complete. Returns how many were approved.</summary>
    public async Task<int> ApprovePendingQuestionsAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        if (!await db.Quizzes.AnyAsync(x => x.Id == quizId && !x.IsArchived, cancellationToken)) throw new KeyNotFoundException("Quiz not found.");
        var pending = await db.Questions.Where(q => q.QuizId == quizId && (!q.IsActive || !q.IsApproved)).ToListAsync(cancellationToken);
        var approved = 0;
        foreach (var question in pending)
        {
            var options = ParseOptions(question.OptionsJson);
            var correct = ParseIndices(question.CorrectOptionIndicesJson, question.CorrectOptionIndex);
            if (string.IsNullOrWhiteSpace(question.Text) || options.Count < 2 || correct.Count == 0 || correct.Any(i => i < 0 || i >= options.Count)) continue;
            question.IsActive = true; question.IsApproved = true; question.UpdatedUtc = DateTime.UtcNow; approved++;
        }
        if (approved > 0) { await TouchQuizAsync(quizId, cancellationToken); await db.SaveChangesAsync(cancellationToken); }
        return approved;
    }

    // ------------------------------------------------------------------ legacy lookups / attempts
    public Task<Quiz?> GetByJobAsync(Guid jobId, CancellationToken cancellationToken = default)
        => db.Quizzes.AsNoTracking().Include(q => q.Questions)
            .Where(q => !q.IsArchived && (q.JobOpeningId == jobId || q.JobAssignments.Any(a => a.JobOpeningId == jobId)))
            .OrderByDescending(q => q.CreatedUtc).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<QuizAttemptAdminView>> GetAttemptsAsync(Guid jobId, CancellationToken cancellationToken = default)
        => await AttemptViews(db.QuizAttempts.AsNoTracking().Where(a => a.JobApplication.JobOpeningId == jobId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<QuizAttemptAdminView>> GetAttemptsForQuizAsync(Guid quizId, CancellationToken cancellationToken = default)
        => await AttemptViews(db.QuizAttempts.AsNoTracking().Where(a => a.QuizId == quizId)).ToListAsync(cancellationToken);

    private static IQueryable<QuizAttemptAdminView> AttemptViews(IQueryable<QuizAttempt> attempts)
        => attempts.OrderByDescending(a => a.StartedUtc)
            .Select(a => new QuizAttemptAdminView(a.Id, a.JobApplication.Candidate.DisplayName, a.JobApplication.Candidate.Email!, a.JobApplication.JobOpening.Title, a.Quiz.Title, a.StartedUtc, a.CompletedUtc, a.ScorePercentage, a.Passed, a.FocusLossCount, a.CompletedUtc == null ? "In progress" : (a.Passed == true ? "Passed" : "Failed")));

    // ------------------------------------------------------------------ helpers
    private async Task TouchQuizAsync(Guid quizId, CancellationToken cancellationToken)
    {
        var quiz = await db.Quizzes.SingleOrDefaultAsync(q => q.Id == quizId, cancellationToken);
        if (quiz is not null) quiz.UpdatedUtc = DateTime.UtcNow;
    }

    private async Task NormalizeOrderAsync(Guid quizId, CancellationToken cancellationToken)
    {
        var ordered = await db.Questions.Where(q => q.QuizId == quizId).OrderBy(q => q.SortOrder).ThenBy(q => q.CreatedUtc).ThenBy(q => q.Id).ToListAsync(cancellationToken);
        var changed = false;
        for (var i = 0; i < ordered.Count; i++) if (ordered[i].SortOrder != i + 1) { ordered[i].SortOrder = i + 1; changed = true; }
        if (changed) await db.SaveChangesAsync(cancellationToken);
    }

    private static void Apply(Quiz quiz, QuizDetails d)
    {
        quiz.Title = d.Title.Trim(); quiz.Description = string.IsNullOrWhiteSpace(d.Description) ? null : d.Description.Trim();
        quiz.Instructions = string.IsNullOrWhiteSpace(d.Instructions) ? null : d.Instructions.Trim();
        quiz.TimeLimitMinutes = d.TimeLimitMinutes; quiz.PassingPercentage = d.PassingPercentage; quiz.MaximumAttempts = d.MaximumAttempts;
        quiz.ShuffleQuestions = d.ShuffleQuestions; quiz.ShuffleOptions = d.ShuffleOptions; quiz.ShowResultsImmediately = d.ShowResultsImmediately;
        quiz.FocusWarningThreshold = d.FocusWarningThreshold; quiz.AvailableFromUtc = d.AvailableFromUtc; quiz.AvailableUntilUtc = d.AvailableUntilUtc;
    }

    private static void ValidateDetails(QuizDetails d)
    {
        if (string.IsNullOrWhiteSpace(d.Title)) throw new InvalidOperationException("Quiz title is required.");
        if (d.Title.Trim().Length > 200) throw new InvalidOperationException("Quiz title must be 200 characters or fewer.");
        if (d.TimeLimitMinutes is < 0 or > 240 || d.PassingPercentage is < 1 or > 100 || d.MaximumAttempts is < 1 or > 20 || d.FocusWarningThreshold is < 0 or > 100)
            throw new InvalidOperationException("Quiz settings are outside the allowed range (duration 0-240 minutes, passing score 1-100%, attempts 1-20).");
        if (d.AvailableFromUtc.HasValue && d.AvailableUntilUtc.HasValue && d.AvailableUntilUtc < d.AvailableFromUtc) throw new InvalidOperationException("Quiz availability dates are invalid.");
    }

    /// <summary>Drops blank options and re-maps the correct-answer indexes onto the cleaned list, then validates.</summary>
    private static QuizQuestionDraft NormalizeAndValidate(QuizQuestionDraft draft)
    {
        var kept = new List<string>();
        var map = new Dictionary<int, int>();
        for (var i = 0; i < draft.Options.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(draft.Options[i])) continue;
            map[i] = kept.Count;
            kept.Add(draft.Options[i].Trim());
        }
        var correct = draft.CorrectOptions.Where(map.ContainsKey).Select(i => map[i]).Distinct().OrderBy(i => i).ToList();
        if (string.IsNullOrWhiteSpace(draft.Text)) throw new InvalidOperationException("Question text is required.");
        if (draft.Text.Trim().Length > 1000) throw new InvalidOperationException("Question text must be 1000 characters or fewer.");
        if (kept.Count < 2 || kept.Count > MaxOptions) throw new InvalidOperationException($"A question needs between 2 and {MaxOptions} answer options.");
        if (draft.Marks <= 0 || draft.Marks > 1000) throw new InvalidOperationException("Marks must be greater than zero.");
        if (draft.CorrectOptions.Count == 0 || correct.Count == 0) throw new InvalidOperationException("Select the correct answer.");
        if (draft.Type is not ("SingleChoice" or "MultipleChoice" or "TrueFalse")) throw new InvalidOperationException("The question type is invalid.");
        if (draft.Type is "SingleChoice" or "TrueFalse" && correct.Count != 1) throw new InvalidOperationException("Select exactly one correct answer for this question type.");
        if (draft.Type == "TrueFalse" && kept.Count != 2) throw new InvalidOperationException("A True/False question has exactly two options.");
        return draft with { Options = kept, CorrectOptions = correct };
    }

    private static Question CreateQuestion(Guid quizId, QuizQuestionDraft draft, int sortOrder) => new()
    {
        QuizId = quizId, Text = draft.Text.Trim(), QuestionType = draft.Type, OptionsJson = JsonSerializer.Serialize(draft.Options), CorrectOptionIndex = draft.CorrectOptions[0],
        CorrectOptionIndicesJson = JsonSerializer.Serialize(draft.CorrectOptions), Explanation = draft.Explanation?.Trim(), Category = draft.Category?.Trim(), Difficulty = draft.Difficulty,
        Marks = draft.Marks, SortOrder = sortOrder, IsActive = draft.IsActive, IsApproved = draft.IsApproved
    };

    private static List<string> ParseOptions(string json) { try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; } catch (JsonException) { return []; } }

    private static List<int> ParseIndices(string json, int fallback)
    {
        try { if (JsonSerializer.Deserialize<List<int>>(json) is { Count: > 0 } list) return list; } catch (JsonException) { }
        return [fallback];
    }

    private static string Shorten(string value, int max = 60) => value.Length <= max ? value : value[..max] + "…";
}

public sealed class TrainingService(ApplicationDbContext db) : ITrainingService
{
    public Task<bool> HasAccessAsync(Guid userId, CancellationToken cancellationToken = default)
        => db.LmsAccesses.AnyAsync(l => l.RevokedUtc == null && l.JobApplication.CandidateId == userId, cancellationToken);

    public async Task<IReadOnlyList<TrainingItem>> GetForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var modules = await db.TrainingModules.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ToListAsync(cancellationToken);
        var done = await db.TrainingProgresses.AsNoTracking().Where(p => p.UserId == userId).ToDictionaryAsync(p => p.TrainingModuleId, p => p.CompletedUtc, cancellationToken);
        return modules.Select(m => new TrainingItem(m, done.ContainsKey(m.Id), done.TryGetValue(m.Id, out var at) ? at : (DateTime?)null)).ToList();
    }

    public Task<TrainingModule?> GetModuleAsync(Guid moduleId, CancellationToken cancellationToken = default)
        => db.TrainingModules.AsNoTracking().SingleOrDefaultAsync(m => m.Id == moduleId && m.IsActive, cancellationToken);

    public async Task CompleteAsync(Guid userId, Guid moduleId, CancellationToken cancellationToken = default)
    {
        if (!await db.TrainingModules.AnyAsync(m => m.Id == moduleId && m.IsActive, cancellationToken)) throw new KeyNotFoundException("Training module not found.");
        if (await db.TrainingProgresses.AnyAsync(p => p.UserId == userId && p.TrainingModuleId == moduleId, cancellationToken)) return;
        db.TrainingProgresses.Add(new TrainingProgress { UserId = userId, TrainingModuleId = moduleId });
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class NotificationService(ApplicationDbContext db) : INotificationService
{
    public Task<int> CountUnreadAsync(Guid userId, CancellationToken cancellationToken = default)
        => db.Notifications.CountAsync(n => n.UserId == userId && n.ReadUtc == null, cancellationToken);

    public async Task<IReadOnlyList<Notification>> GetRecentAsync(Guid userId, int take, CancellationToken cancellationToken = default)
        => await db.Notifications.AsNoTracking().Where(n => n.UserId == userId).OrderByDescending(n => n.CreatedUtc).Take(take).ToListAsync(cancellationToken);

    public async Task MarkAllReadAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var unread = await db.Notifications.Where(n => n.UserId == userId && n.ReadUtc == null).ToListAsync(cancellationToken);
        foreach (var n in unread) n.ReadUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class DashboardService(ApplicationDbContext db) : IDashboardService
{
    public async Task<DashboardSummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var counts = await db.JobApplications.GroupBy(a => a.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);
        int Of(params ApplicationStatus[] s) => counts.Where(c => s.Contains(c.Status)).Sum(c => c.Count);
        var total = counts.Sum(c => c.Count);

        return new DashboardSummary(
            TotalJobs: await db.JobOpenings.CountAsync(cancellationToken),
            OpenJobs: await db.JobOpenings.CountAsync(x => x.Status == JobStatus.Published, cancellationToken),
            TotalCandidates: await db.JobApplications.Select(a => a.CandidateId).Distinct().CountAsync(cancellationToken),
            TotalApplications: total,
            ActiveApplications: counts.Where(c => !Pipeline.IsFinal(c.Status)).Sum(c => c.Count),
            PendingTaReview: Of(ApplicationStatus.TaReview),
            UpcomingInterviews: await db.Interviews.CountAsync(i => i.Status == InterviewStatus.Scheduled && i.ScheduledUtc >= now, cancellationToken),
            OffersOutstanding: Of(ApplicationStatus.OfferExtended),
            Hired: Of(ApplicationStatus.Onboarding),
            NotQualified: Of(ApplicationStatus.NotQualifiedResume, ApplicationStatus.NotQualifiedQuiz),
            Rejected: Of(ApplicationStatus.Rejected, ApplicationStatus.OfferDeclined));
    }

    /// <summary>For steps 2-13: how many applications have reached each step (based on status history).</summary>
    public async Task<IReadOnlyList<FunnelStep>> GetFunnelAsync(CancellationToken cancellationToken = default)
    {
        var history = await db.StatusHistories.AsNoTracking().Select(h => new { h.JobApplicationId, h.Status }).ToListAsync(cancellationToken);
        var maxStep = history.GroupBy(h => h.JobApplicationId).Select(g => g.Max(x => Pipeline.StepOf(x.Status))).ToList();
        var total = await db.JobApplications.CountAsync(cancellationToken);

        return Pipeline.Steps.Where(s => s.Number >= 2)
            .Select(s => new FunnelStep(s.Number, s.Name, s.Number <= 3 ? total : maxStep.Count(m => m >= s.Number)))
            .ToList();
    }
}
