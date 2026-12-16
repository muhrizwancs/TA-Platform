using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using S = TalentAcquisition.Core.ApplicationStatus;

namespace TalentAcquisition.Infrastructure;

/// <summary>
/// Implements steps 4-13 of the hiring blueprint. Every status change goes through <see cref="Transition"/>,
/// which enforces the allowed pipeline, writes status history, and (via helpers) notifications and audit entries.
/// </summary>
public sealed class HiringWorkflowService(
    ApplicationDbContext db,
    IResumeTextExtractor extractor,
    IResumeEvaluator evaluator,
    ISecureFileStorage storage,
    IOptions<WorkflowOptions> options) : IHiringWorkflowService
{
    private readonly WorkflowOptions settings = options.Value;

    private static readonly Dictionary<S, S[]> Allowed = new()
    {
        [S.Submitted] = [S.NotQualifiedResume, S.QuizPending, S.VideoPending, S.Rejected, S.Withdrawn],
        [S.NotQualifiedResume] = [S.QuizPending, S.VideoPending],           // only through a TA override
        [S.QuizPending] = [S.NotQualifiedQuiz, S.VideoPending, S.Rejected, S.Withdrawn],
        [S.VideoPending] = [S.TaReview, S.Rejected, S.Withdrawn],
        [S.TaReview] = [S.TaInterview, S.Rejected, S.Withdrawn],
        [S.TaInterview] = [S.HiringInterview, S.Rejected, S.Withdrawn],
        [S.HiringInterview] = [S.FinalApproval, S.Rejected, S.Withdrawn],
        [S.FinalApproval] = [S.HrProcessing, S.Rejected, S.Withdrawn],
        [S.HrProcessing] = [S.OfferExtended, S.Rejected, S.Withdrawn],
        [S.OfferExtended] = [S.Onboarding, S.OfferDeclined, S.Rejected, S.Withdrawn],
        [S.Withdrawn] = [],
    };

    // ------------------------------------------------------------------ step 4
    public async Task<ResumeEvaluation> EvaluateResumeAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        var app = await db.JobApplications.Include(x => x.JobOpening).Include(x => x.Resume).ThenInclude(r => r!.Evaluation)
            .SingleOrDefaultAsync(x => x.Id == applicationId, cancellationToken) ?? throw new KeyNotFoundException("Application not found.");
        if (app.Status != S.Submitted) throw new InvalidOperationException("This application has already been evaluated.");
        var resume = app.Resume ?? throw new InvalidOperationException("No CV has been uploaded for this application.");

        var evaluation = resume.Evaluation;
        if (evaluation is null)
        {
            evaluation = new ResumeEvaluation { ResumeId = resume.Id };
            db.ResumeEvaluations.Add(evaluation);
        }

        var text = string.Empty;
        await using (var stream = await storage.OpenReadAsync(resume.StoragePath, cancellationToken))
        {
            if (stream is not null) text = await extractor.ExtractTextAsync(stream, Path.GetExtension(resume.StoragePath), cancellationToken);
        }

        ResumeEvaluationResult? result = null;
        string? failure = null;
        if (text.Trim().Length < 50) failure = "The CV text could not be read (it may be a scanned image). A TA member must evaluate it manually.";
        else
        {
            try
            {
                var job = app.JobOpening;
                result = await evaluator.EvaluateAsync(new ResumeEvaluationInput(job.Title, job.Description, job.Responsibilities, job.EligibilityCriteria, job.RequiredSkills, text, job.UseAiScoring), cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                failure = "The automatic evaluation failed. A TA member must evaluate this CV manually.";
            }
        }

        evaluation.EvaluatedUtc = DateTime.UtcNow;
        if (result is null)
        {
            evaluation.Status = EvaluationStatus.Failed;
            evaluation.Summary = failure;
            db.StatusHistories.Add(new ApplicationStatusHistory { JobApplicationId = app.Id, Status = S.Submitted, Comment = failure });
            await NotifyRoleAsync(AppRoles.TalentAcquisition, "Manual CV evaluation needed", $"{app.JobOpening.Title}: {failure}", $"/Applications/Details/{app.Id}", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return evaluation;
        }

        var passed = result.Score >= app.JobOpening.MinMatchScore;
        evaluation.Status = EvaluationStatus.Completed;
        evaluation.MatchScore = result.Score;
        evaluation.Passed = passed;
        evaluation.Summary = result.Summary;
        evaluation.ProviderName = result.Provider;
        evaluation.MatchedSkillsJson = JsonSerializer.Serialize(result.MatchedSkills);
        evaluation.MissingSkillsJson = JsonSerializer.Serialize(result.MissingSkills);

        var link = $"/Applications/Track/{app.Id}";
        if (passed)
        {
            var next = await NextAfterResumeAsync(app.JobOpeningId, cancellationToken);
            Transition(app, next, null, $"AI resume evaluation: Match ({result.Score}% of required {app.JobOpening.MinMatchScore}%).");
            Notify(app.CandidateId, "Resume matched", next == S.QuizPending
                ? $"Your CV matches {app.JobOpening.Title}. Please complete the online quiz."
                : $"Your CV matches {app.JobOpening.Title}. Please record your video.", link);
        }
        else
        {
            Transition(app, S.NotQualifiedResume, null, $"AI resume evaluation: No Match ({result.Score}%, required {app.JobOpening.MinMatchScore}%).");
            Notify(app.CandidateId, "Application update", $"Thank you for applying for {app.JobOpening.Title}. Unfortunately your profile does not match the requirements for this role.", link);
        }
        Audit(null, "ResumeEvaluated", app.Id, new { result.Score, passed, result.Provider });
        await db.SaveChangesAsync(cancellationToken);
        return evaluation;
    }

    public async Task OverrideResumeDecisionAsync(Guid applicationId, Guid userId, bool proceed, string comment, CancellationToken cancellationToken = default)
    {
        RequireText(comment, "A comment is required for a manual resume decision.");
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.Status is not (S.Submitted or S.NotQualifiedResume)) throw new InvalidOperationException("The resume decision can only be changed before the quiz.");
        if (!proceed && app.Status == S.NotQualifiedResume) throw new InvalidOperationException("This application is already marked as not qualified.");

        if (proceed)
        {
            var next = await NextAfterResumeAsync(app.JobOpeningId, cancellationToken);
            Transition(app, next, userId, $"Manual TA decision: proceed. {comment}");
            Notify(app.CandidateId, "Application update", $"Your application for {app.JobOpening.Title} moved forward. Open it to continue.", $"/Applications/Track/{app.Id}");
        }
        else
        {
            Transition(app, S.NotQualifiedResume, userId, $"Manual TA decision: not qualified. {comment}");
            Notify(app.CandidateId, "Application update", $"Thank you for applying for {app.JobOpening.Title}. Unfortunately your profile does not match the requirements for this role.", $"/Applications/Track/{app.Id}");
        }
        Audit(userId, "ResumeDecisionOverride", app.Id, new { proceed, comment });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ step 5
    public async Task<QuizTakeModel?> StartQuizAsync(Guid applicationId, Guid candidateId, CancellationToken cancellationToken = default)
    {
        var app = await db.JobApplications.Include(x => x.JobOpening).SingleOrDefaultAsync(x => x.Id == applicationId && x.CandidateId == candidateId, cancellationToken);
        if (app is null || app.Status != S.QuizPending) return null;
        var now = DateTime.UtcNow;
        var passedQuizIds = await PassedQuizIdsAsync(applicationId, cancellationToken);
        var quiz = (await AvailableQuizzesForJob(app.JobOpeningId, now).Include(q => q.Questions).ToListAsync(cancellationToken))
            .FirstOrDefault(q => !passedQuizIds.Contains(q.Id) && q.Questions.Any(x => x.IsActive && x.IsApproved));
        if (quiz is null) return null;
        // Never assign a filtered list back to the tracked navigation: EF would treat the dropped questions as removed and delete them.
        var usableQuestions = quiz.Questions.Where(q => q.IsActive && q.IsApproved).ToList();
        var completedAttempts = await db.QuizAttempts.CountAsync(a => a.JobApplicationId == applicationId && a.QuizId == quiz.Id && a.CompletedUtc != null, cancellationToken);
        if (completedAttempts >= Math.Max(1, quiz.MaximumAttempts)) throw new InvalidOperationException("The maximum number of quiz attempts has been reached.");
        var attempt = await db.QuizAttempts.Include(a => a.Answers).FirstOrDefaultAsync(a => a.JobApplicationId == applicationId && a.QuizId == quiz.Id && a.CompletedUtc == null, cancellationToken);
        if (attempt is null)
        {
            var questionIds = usableQuestions.OrderBy(q => q.SortOrder).Select(q => q.Id).ToList();
            if (quiz.ShuffleQuestions) Shuffle(questionIds);
            var initialOptionOrders = new Dictionary<Guid, int[]>();
            foreach (var question in usableQuestions)
            {
                var order = Enumerable.Range(0, JsonSerializer.Deserialize<List<string>>(question.OptionsJson)?.Count ?? 0).ToArray();
                if (quiz.ShuffleOptions) Shuffle(order);
                initialOptionOrders[question.Id] = order;
            }
            attempt = new QuizAttempt
            {
                QuizId = quiz.Id, JobApplicationId = applicationId, DeadlineUtc = quiz.TimeLimitMinutes > 0 ? DateTime.UtcNow.AddMinutes(quiz.TimeLimitMinutes) : null,
                QuestionOrderJson = JsonSerializer.Serialize(questionIds), OptionOrderJson = JsonSerializer.Serialize(initialOptionOrders)
            };
            db.QuizAttempts.Add(attempt);
            await db.SaveChangesAsync(cancellationToken);
        }

        if (attempt.DeadlineUtc.HasValue && DateTime.UtcNow >= attempt.DeadlineUtc.Value)
        {
            await FinalizeExpiredQuizAsync(app, attempt, cancellationToken);
            return null;
        }
        var orderIds = JsonSerializer.Deserialize<List<Guid>>(attempt.QuestionOrderJson) ?? usableQuestions.OrderBy(q => q.SortOrder).Select(q => q.Id).ToList();
        var optionOrders = JsonSerializer.Deserialize<Dictionary<Guid, int[]>>(attempt.OptionOrderJson) ?? [];
        var byId = usableQuestions.ToDictionary(q => q.Id);
        var questions = orderIds.Where(byId.ContainsKey).Select(id =>
        {
            var question = byId[id];
            var options = JsonSerializer.Deserialize<List<string>>(question.OptionsJson) ?? [];
            var order = optionOrders.TryGetValue(id, out var savedOrder) ? savedOrder : Enumerable.Range(0, options.Count).ToArray();
            var selected = attempt.Answers.Where(a => a.QuestionId == id).SelectMany(a => JsonSerializer.Deserialize<List<int>>(a.SelectedOptionIndicesJson) ?? [a.SelectedOptionIndex]).ToList();
            return new QuizQuestionView(id, question.Text, question.QuestionType, order.Where(i => i >= 0 && i < options.Count).Select(i => options[i]).ToList(), order, selected.Select(x => Array.IndexOf(order, x)).Where(x => x >= 0).ToList());
        }).ToList();
        var remaining = attempt.DeadlineUtc.HasValue ? Math.Max(0, (int)(attempt.DeadlineUtc.Value - DateTime.UtcNow).TotalSeconds) : 0;
        return new QuizTakeModel(applicationId, app.JobOpening.Title, quiz.Title, quiz.PassingPercentage, quiz.TimeLimitMinutes, remaining, questions, attempt.CurrentQuestionIndex, attempt.FocusLossCount, quiz.FocusWarningThreshold);
    }

    public async Task SaveQuizAnswerAsync(Guid applicationId, Guid candidateId, Guid questionId, IReadOnlyList<int> selectedOptions, int questionIndex, CancellationToken cancellationToken = default)
    {
        var attempt = await db.QuizAttempts.Include(a => a.Quiz).ThenInclude(q => q.Questions).Include(a => a.JobApplication).SingleOrDefaultAsync(a => a.JobApplicationId == applicationId && a.JobApplication.CandidateId == candidateId && a.CompletedUtc == null, cancellationToken) ?? throw new KeyNotFoundException("Quiz attempt not found.");
        if (attempt.DeadlineUtc.HasValue && DateTime.UtcNow >= attempt.DeadlineUtc.Value) throw new InvalidOperationException("The quiz time has expired.");
        var question = attempt.Quiz.Questions.SingleOrDefault(q => q.Id == questionId && q.IsActive && q.IsApproved) ?? throw new KeyNotFoundException("Question not found.");
        var options = JsonSerializer.Deserialize<List<string>>(question.OptionsJson) ?? [];
        if (selectedOptions.Any(x => x < 0 || x >= options.Count)) throw new InvalidOperationException("Invalid answer option.");
        var answer = await db.QuizAnswers.SingleOrDefaultAsync(a => a.QuizAttemptId == attempt.Id && a.QuestionId == questionId, cancellationToken);
        if (answer is null) { answer = new QuizAnswer { QuizAttemptId = attempt.Id, QuestionId = questionId }; db.QuizAnswers.Add(answer); }
        answer.SelectedOptionIndicesJson = JsonSerializer.Serialize(selectedOptions.Distinct().OrderBy(x => x));
        answer.SelectedOptionIndex = selectedOptions.FirstOrDefault(-1);
        answer.SavedUtc = DateTime.UtcNow;
        attempt.CurrentQuestionIndex = Math.Max(0, questionIndex); attempt.LastSavedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task WithdrawAsync(Guid applicationId, Guid candidateId, CancellationToken cancellationToken = default)
    {
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.CandidateId != candidateId) throw new KeyNotFoundException("Application not found.");
        if (Pipeline.IsFinal(app.Status)) throw new InvalidOperationException("This application can no longer be withdrawn.");
        Transition(app, S.Withdrawn, candidateId, "Application withdrawn by candidate.");
        Notify(app.CandidateId, "Application withdrawn", $"Your application for {app.JobOpening.Title} was withdrawn.", $"/Applications/Track/{app.Id}");
        Audit(candidateId, "ApplicationWithdrawn", app.Id, null);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordQuizIntegrityEventAsync(Guid applicationId, Guid candidateId, string eventType, CancellationToken cancellationToken = default)
    {
        var attempt = await db.QuizAttempts.SingleOrDefaultAsync(a => a.JobApplicationId == applicationId && a.JobApplication.CandidateId == candidateId && a.CompletedUtc == null, cancellationToken) ?? throw new KeyNotFoundException("Quiz attempt not found.");
        if (eventType is not ("visibility-hidden" or "focus-lost")) throw new InvalidOperationException("Unsupported quiz event.");
        attempt.FocusLossCount++;
        db.QuizIntegrityEvents.Add(new QuizIntegrityEvent { QuizAttemptId = attempt.Id, EventType = eventType });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<QuizResult> SubmitQuizAsync(Guid applicationId, Guid candidateId, IReadOnlyDictionary<Guid, int> answers, CancellationToken cancellationToken = default)
    {
        var expanded = answers.ToDictionary(x => x.Key, x => (IReadOnlyList<int>)[x.Value]);
        return await SubmitQuizInternalAsync(applicationId, candidateId, expanded, cancellationToken);
    }

    private async Task<QuizResult> SubmitQuizInternalAsync(Guid applicationId, Guid candidateId, IReadOnlyDictionary<Guid, IReadOnlyList<int>> answers, CancellationToken cancellationToken)
    {
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.CandidateId != candidateId) throw new KeyNotFoundException("Application not found.");
        if (app.Status != S.QuizPending) throw new InvalidOperationException("The quiz is not available for this application.");
        var attempt = await db.QuizAttempts.Include(a => a.Quiz).ThenInclude(q => q.Questions).Include(a => a.Answers).FirstOrDefaultAsync(a => a.JobApplicationId == applicationId && a.CompletedUtc == null, cancellationToken) ?? throw new InvalidOperationException("The quiz has not been started.");
        // Only the questions the candidate could actually see (active + approved) count; scoring is weighted by marks.
        var questions = attempt.Quiz.Questions.Where(q => q.IsActive && q.IsApproved).ToList();
        var savedAnswers = attempt.Answers.ToDictionary(a => a.QuestionId, a => (IReadOnlyList<int>)(JsonSerializer.Deserialize<List<int>>(a.SelectedOptionIndicesJson) ?? [a.SelectedOptionIndex]));
        var correct = 0;
        var earnedMarks = 0m;
        foreach (var question in questions)
        {
            if (!answers.TryGetValue(question.Id, out var selected) && !savedAnswers.TryGetValue(question.Id, out selected)) continue;
            var key = JsonSerializer.Deserialize<List<int>>(question.CorrectOptionIndicesJson) is { Count: > 0 } savedKey ? savedKey : [question.CorrectOptionIndex];
            if (selected.OrderBy(x => x).SequenceEqual(key.OrderBy(x => x))) { correct++; earnedMarks += question.Marks; }
        }
        var totalMarks = questions.Sum(q => q.Marks);
        var score = totalMarks <= 0 ? 0m : Math.Round(earnedMarks * 100m / totalMarks, 2);
        var timedOut = attempt.DeadlineUtc.HasValue && DateTime.UtcNow >= attempt.DeadlineUtc.Value;
        attempt.CompletedUtc = DateTime.UtcNow; attempt.ScorePercentage = score; attempt.Passed = !timedOut && score >= attempt.Quiz.PassingPercentage;
        var link = $"/Applications/Track/{app.Id}";
        var moreQuizzes = false;
        if (attempt.Passed == true)
        {
            await db.SaveChangesAsync(cancellationToken);   // persist this attempt first so the "passed" lookup below sees it
            moreQuizzes = await HasRemainingQuizAsync(app, attempt.QuizId, cancellationToken);
            if (moreQuizzes) Notify(app.CandidateId, "Quiz passed", $"Well done! Your application for {app.JobOpening.Title} has another quiz to complete.", link);
            else { Transition(app, S.VideoPending, candidateId, $"Quiz passed with {score}% (required {attempt.Quiz.PassingPercentage}%)."); Notify(app.CandidateId, "Quiz passed", "Well done! Next, please record your short video.", link); }
        }
        else { Transition(app, S.NotQualifiedQuiz, candidateId, timedOut ? "Quiz submitted after the time limit." : $"Quiz failed with {score}% (required {attempt.Quiz.PassingPercentage}%)."); Notify(app.CandidateId, "Application update", $"Thank you for completing the quiz for {app.JobOpening.Title}. Unfortunately you did not reach the passing score.", link); }
        Audit(candidateId, "QuizSubmitted", app.Id, new { score, passed = attempt.Passed, timedOut });
        await db.SaveChangesAsync(cancellationToken);
        return new QuizResult(score, attempt.Passed == true, correct, questions.Count, timedOut, moreQuizzes);
    }

    public Task<QuizResult> SubmitQuizSelectionsAsync(Guid applicationId, Guid candidateId, IReadOnlyDictionary<Guid, IReadOnlyList<int>> answers, CancellationToken cancellationToken = default)
        => SubmitQuizInternalAsync(applicationId, candidateId, answers, cancellationToken);

    private async Task FinalizeExpiredQuizAsync(JobApplication app, QuizAttempt attempt, CancellationToken cancellationToken)
    {
        attempt.CompletedUtc = DateTime.UtcNow; attempt.ScorePercentage = 0; attempt.Passed = false;
        Transition(app, S.NotQualifiedQuiz, app.CandidateId, "Quiz expired before submission.");
        Audit(app.CandidateId, "QuizExpired", app.Id, null);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void Shuffle<T>(IList<T> values)
    {
        for (var i = values.Count - 1; i > 0; i--) { var j = Random.Shared.Next(i + 1); (values[i], values[j]) = (values[j], values[i]); }
    }

    // ------------------------------------------------------------------ step 6
    public async Task SubmitVideoAsync(Guid applicationId, Guid candidateId, StoredFile file, int durationSeconds, CancellationToken cancellationToken = default)
    {
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.CandidateId != candidateId) throw new KeyNotFoundException("Application not found.");
        if (app.Status != S.VideoPending) throw new InvalidOperationException("A video cannot be submitted at this stage.");
        if (durationSeconds < settings.VideoMinSeconds || durationSeconds > settings.VideoMaxSeconds)
            throw new InvalidOperationException($"The video must be between {settings.VideoMinSeconds} seconds and {settings.VideoMaxSeconds} seconds long.");

        db.VideoSubmissions.Add(new VideoSubmission
        {
            JobApplicationId = app.Id, OriginalFileName = file.OriginalFileName, StoragePath = file.StoragePath,
            ContentType = file.ContentType, FileSizeBytes = file.Size, DurationSeconds = durationSeconds
        });
        Transition(app, S.TaReview, candidateId, $"Video submitted ({durationSeconds}s).");
        Notify(app.CandidateId, "Video received", "Thank you! The Talent Acquisition team will now review your application.", $"/Applications/Track/{app.Id}");
        await NotifyRoleAsync(AppRoles.TalentAcquisition, "Application ready for review", $"{app.JobOpening.Title}: resume, quiz and video are complete.", $"/Applications/Details/{app.Id}", cancellationToken);
        await NotifyRoleAsync(AppRoles.Management, "Video awaiting review", $"A candidate video for {app.JobOpening.Title} is ready.", $"/Applications/Details/{app.Id}", cancellationToken);
        Audit(candidateId, "VideoSubmitted", app.Id, new { durationSeconds, file.Size });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ReviewVideoAsync(Guid videoSubmissionId, Guid reviewerId, VideoReviewDecision decision, string? comments, CancellationToken cancellationToken = default)
    {
        if (decision == VideoReviewDecision.Pending) throw new InvalidOperationException("Choose approve or reject.");
        var video = await db.VideoSubmissions.Include(v => v.Reviews).SingleOrDefaultAsync(v => v.Id == videoSubmissionId, cancellationToken)
            ?? throw new KeyNotFoundException("Video not found.");
        var review = video.Reviews.FirstOrDefault(r => r.ReviewerId == reviewerId);
        if (review is null)
        {
            review = new VideoReview { VideoSubmissionId = video.Id, ReviewerId = reviewerId };
            db.VideoReviews.Add(review);
        }
        review.Decision = decision;
        review.Comments = comments?.Trim();
        review.ReviewedUtc = DateTime.UtcNow;
        Audit(reviewerId, "VideoReviewed", video.JobApplicationId, new { decision });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ step 7
    public async Task TaReviewDecisionAsync(Guid applicationId, Guid reviewerId, bool proceed, string? comment, CancellationToken cancellationToken = default)
    {
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.Status != S.TaReview) throw new InvalidOperationException("This application is not awaiting TA review.");
        var link = $"/Applications/Track/{app.Id}";
        if (proceed)
        {
            Transition(app, S.TaInterview, reviewerId, Join("TA review: approved for interview.", comment));
            Notify(app.CandidateId, "Good news", $"You have been shortlisted for {app.JobOpening.Title}. We will contact you to schedule an interview.", link);
        }
        else
        {
            RequireText(comment, "A reason is required when rejecting.");
            Transition(app, S.Rejected, reviewerId, Join("TA review: not selected.", comment));
            Notify(app.CandidateId, "Application update", $"Thank you for your interest in {app.JobOpening.Title}. We will not be moving forward with your application.", link);
        }
        Audit(reviewerId, "TaReviewDecision", app.Id, new { proceed, comment });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ steps 8, 9, 12
    public async Task<Interview> ScheduleInterviewAsync(Guid applicationId, InterviewType type, InterviewMode mode, DateTime scheduledUtc, string? details, Guid scheduledById, CancellationToken cancellationToken = default)
    {
        var app = await db.JobApplications.Include(x => x.JobOpening).Include(x => x.Interviews)
            .SingleOrDefaultAsync(x => x.Id == applicationId, cancellationToken) ?? throw new KeyNotFoundException("Application not found.");
        var required = type switch
        {
            InterviewType.TalentAcquisition => S.TaInterview,
            InterviewType.HiringDepartment => S.HiringInterview,
            _ => S.HrProcessing
        };
        if (app.Status != required) throw new InvalidOperationException($"A {type} interview can only be scheduled while the application is at the '{required}' stage.");
        if (scheduledUtc < DateTime.UtcNow.AddMinutes(-5)) throw new InvalidOperationException("The interview time must be in the future.");
        if (mode == InterviewMode.Physical) RequireText(details, "Please enter the address / room for a physical interview.");

        foreach (var open in app.Interviews.Where(i => i.Type == type && i.Status == InterviewStatus.Scheduled))
            open.Status = InterviewStatus.Cancelled;

        var interview = new Interview
        {
            JobApplicationId = app.Id, Type = type, Mode = mode, ScheduledUtc = scheduledUtc,
            MeetingDetails = details?.Trim(), ScheduledById = scheduledById
        };
        db.Interviews.Add(interview);

        var who = type switch { InterviewType.TalentAcquisition => "Talent Acquisition", InterviewType.HiringDepartment => "hiring department", _ => "HR" };
        Notify(app.CandidateId, "Interview scheduled",
            $"{mode} interview with the {who} team for {app.JobOpening.Title} on {scheduledUtc.ToLocalTime():yyyy-MM-dd HH:mm}." + (string.IsNullOrWhiteSpace(details) ? "" : $" Details: {details.Trim()}"),
            $"/Applications/Track/{app.Id}");
        Audit(scheduledById, "InterviewScheduled", app.Id, new { type, mode, scheduledUtc });
        await db.SaveChangesAsync(cancellationToken);
        return interview;
    }

    public async Task RecordInterviewFeedbackAsync(Guid interviewId, Guid reviewerId, bool recommend, int rating, string comments, CancellationToken cancellationToken = default)
    {
        RequireText(comments, "Feedback comments are required.");
        if (rating is < 1 or > 5) throw new InvalidOperationException("Rating must be between 1 and 5.");
        var interview = await db.Interviews.Include(i => i.JobApplication).ThenInclude(a => a.JobOpening)
            .SingleOrDefaultAsync(i => i.Id == interviewId, cancellationToken) ?? throw new KeyNotFoundException("Interview not found.");
        if (interview.Status != InterviewStatus.Scheduled) throw new InvalidOperationException("This interview is already closed.");

        interview.Status = InterviewStatus.Completed;
        interview.UpdatedUtc = DateTime.UtcNow;
        db.InterviewFeedbacks.Add(new InterviewFeedback { InterviewId = interview.Id, ReviewerId = reviewerId, Rating = rating, Comments = comments.Trim(), RecommendSelection = recommend });

        var app = interview.JobApplication;
        var link = $"/Applications/Track/{app.Id}";
        var staffLink = $"/Applications/Details/{app.Id}";
        if (interview.Type == InterviewType.TalentAcquisition && app.Status == S.TaInterview)
        {
            if (recommend)
            {
                Transition(app, S.HiringInterview, reviewerId, "TA interview passed. Forwarded to the hiring department.");
                Notify(app.CandidateId, "Application update", "You passed the first interview. The hiring department will contact you for the next interview.", link);
                await NotifyRoleAsync(AppRoles.HiringDepartment, "Candidate forwarded", $"{app.JobOpening.Title}: a candidate is ready for a hiring department interview.", staffLink, cancellationToken);
            }
            else
            {
                Transition(app, S.Rejected, reviewerId, "Not selected after TA interview.");
                Notify(app.CandidateId, "Application update", $"Thank you for interviewing for {app.JobOpening.Title}. We will not be moving forward with your application.", link);
            }
        }
        else if (interview.Type == InterviewType.HiringDepartment && app.Status == S.HiringInterview)
        {
            if (recommend)
            {
                Transition(app, S.FinalApproval, reviewerId, "Hiring department approved the candidate.");
                await NotifyRoleAsync(AppRoles.TalentAcquisition, "Final approval needed", $"{app.JobOpening.Title}: the hiring department approved a candidate.", staffLink, cancellationToken);
            }
            else
            {
                Transition(app, S.Rejected, reviewerId, "Not selected after hiring department interview.");
                Notify(app.CandidateId, "Application update", $"Thank you for interviewing for {app.JobOpening.Title}. We will not be moving forward with your application.", link);
            }
        }
        Audit(reviewerId, "InterviewFeedback", app.Id, new { interview.Type, recommend, rating });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ steps 10, 11
    public async Task ForwardToHrAsync(Guid applicationId, Guid userId, string? comment, CancellationToken cancellationToken = default)
    {
        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.Status != S.FinalApproval) throw new InvalidOperationException("The application is not awaiting final approval.");

        db.HiringApprovals.Add(new HiringApproval { JobApplicationId = app.Id, ApproverId = userId, Decision = ApprovalDecision.Approved, Comments = comment?.Trim(), DecidedUtc = DateTime.UtcNow });
        Transition(app, S.HrProcessing, userId, Join("Final approval granted. Forwarded to HR.", comment));

        if (!await db.LmsAccesses.AnyAsync(l => l.JobApplicationId == app.Id, cancellationToken))
            db.LmsAccesses.Add(new LmsAccess { JobApplicationId = app.Id, ExternalUrl = settings.ExternalLmsUrl ?? string.Empty });

        Notify(app.CandidateId, "You have been selected", "Congratulations! You now have access to the learning portal while HR completes the onboarding process.", "/Learning");
        await NotifyRoleAsync(AppRoles.HrDepartment, "Candidate forwarded to HR", $"{app.JobOpening.Title}: a selected candidate is ready for HR processing.", $"/Applications/Details/{app.Id}", cancellationToken);
        Audit(userId, "ForwardedToHr", app.Id, new { comment });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ step 12
    public async Task<Offer> IssueOfferAsync(Guid applicationId, Guid issuedById, OfferDraft draft, CancellationToken cancellationToken = default)
    {
        RequireText(draft.PositionTitle, "Position title is required.");
        RequireText(draft.Compensation, "Compensation details are required.");
        if (draft.StartDate.Date <= DateTime.Today) throw new InvalidOperationException("The start date must be in the future.");
        if (draft.ValidDays is < 1 or > 30) throw new InvalidOperationException("The offer must stay valid for 1 to 30 days.");

        var app = await LoadAsync(applicationId, cancellationToken);
        if (app.Status != S.HrProcessing) throw new InvalidOperationException("An offer can only be issued while the application is with HR.");
        if (await db.Offers.AnyAsync(o => o.JobApplicationId == app.Id, cancellationToken)) throw new InvalidOperationException("An offer has already been issued.");

        var offer = new Offer
        {
            JobApplicationId = app.Id, PositionTitle = draft.PositionTitle.Trim(), StartDate = draft.StartDate.Date,
            Compensation = draft.Compensation.Trim(), AdditionalTerms = draft.AdditionalTerms?.Trim(), IssuedById = issuedById,
            IssuedUtc = DateTime.UtcNow, ExpiresUtc = DateTime.UtcNow.AddDays(draft.ValidDays)
        };
        db.Offers.Add(offer);
        Transition(app, S.OfferExtended, issuedById, "Offer letter issued.");
        Notify(app.CandidateId, "Offer letter", $"Your official offer for {offer.PositionTitle} is ready. Please review and respond.", $"/Offers/Letter/{app.Id}");
        Audit(issuedById, "OfferIssued", app.Id, new { offer.PositionTitle, offer.StartDate });
        await db.SaveChangesAsync(cancellationToken);
        return offer;
    }

    // ------------------------------------------------------------------ step 13
    public async Task RespondToOfferAsync(Guid applicationId, Guid candidateId, bool accept, CancellationToken cancellationToken = default)
    {
        var app = await db.JobApplications.Include(x => x.JobOpening).Include(x => x.Offer)
            .SingleOrDefaultAsync(x => x.Id == applicationId && x.CandidateId == candidateId, cancellationToken) ?? throw new KeyNotFoundException("Application not found.");
        var offer = app.Offer;
        if (app.Status != S.OfferExtended || offer is null || offer.Status != OfferStatus.Issued) throw new InvalidOperationException("There is no open offer to respond to.");
        if (offer.ExpiresUtc < DateTime.UtcNow) throw new InvalidOperationException("This offer has expired. Please contact HR.");

        offer.Status = accept ? OfferStatus.Accepted : OfferStatus.Declined;
        offer.RespondedUtc = DateTime.UtcNow;
        Transition(app, accept ? S.Onboarding : S.OfferDeclined, candidateId, accept ? "Candidate accepted the offer." : "Candidate declined the offer.");
        await NotifyRoleAsync(AppRoles.HrDepartment, accept ? "Offer accepted" : "Offer declined", $"{app.JobOpening.Title}: the candidate {(accept ? "accepted" : "declined")} the offer.", $"/Applications/Details/{app.Id}", cancellationToken);
        if (accept) Notify(app.CandidateId, "Welcome aboard", "Congratulations on accepting the offer! Continue your onboarding in the learning portal.", "/Learning");
        Audit(candidateId, accept ? "OfferAccepted" : "OfferDeclined", app.Id, null);
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ any active stage
    public async Task RejectAsync(Guid applicationId, Guid userId, string reason, CancellationToken cancellationToken = default)
    {
        RequireText(reason, "A reason is required when rejecting an application.");
        var app = await LoadAsync(applicationId, cancellationToken);
        Transition(app, S.Rejected, userId, $"Rejected: {reason.Trim()}");
        Notify(app.CandidateId, "Application update", $"Thank you for your interest in {app.JobOpening.Title}. We will not be moving forward with your application.", $"/Applications/Track/{app.Id}");
        Audit(userId, "ApplicationRejected", app.Id, new { reason });
        await db.SaveChangesAsync(cancellationToken);
    }

    // ------------------------------------------------------------------ helpers
    private async Task<JobApplication> LoadAsync(Guid id, CancellationToken cancellationToken)
        => await db.JobApplications.Include(x => x.JobOpening).SingleOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw new KeyNotFoundException("Application not found.");

    private async Task<S> NextAfterResumeAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var hasQuiz = await AvailableQuizzesForJob(jobId, null).AnyAsync(q => q.Questions.Any(x => x.IsActive && x.IsApproved), cancellationToken);
        return hasQuiz ? S.QuizPending : S.VideoPending;
    }

    /// <summary>
    /// Quizzes a candidate of this job may take: published (active, not archived) and assigned through JobQuizAssignments
    /// (or, for quizzes created before reusable quizzes existed, still owned by the job). Ordered by assignment order.
    /// Draft and archived quizzes are never offered. When <paramref name="now"/> is given the availability window applies too.
    /// </summary>
    private IQueryable<Quiz> AvailableQuizzesForJob(Guid jobId, DateTime? now)
    {
        var query = db.Quizzes.Where(q => !q.IsArchived && q.IsActive && (q.JobOpeningId == jobId || q.JobAssignments.Any(a => a.JobOpeningId == jobId)));
        if (now is DateTime moment) query = query.Where(q => (!q.AvailableFromUtc.HasValue || q.AvailableFromUtc <= moment) && (!q.AvailableUntilUtc.HasValue || q.AvailableUntilUtc >= moment));
        return query.OrderBy(q => q.JobAssignments.Where(a => a.JobOpeningId == jobId).Select(a => (int?)a.SortOrder).FirstOrDefault() ?? int.MaxValue).ThenBy(q => q.CreatedUtc);
    }

    private async Task<HashSet<Guid>> PassedQuizIdsAsync(Guid applicationId, CancellationToken cancellationToken)
        => (await db.QuizAttempts.Where(a => a.JobApplicationId == applicationId && a.CompletedUtc != null && a.Passed == true).Select(a => a.QuizId).ToListAsync(cancellationToken)).ToHashSet();

    private async Task<bool> HasRemainingQuizAsync(JobApplication app, Guid justPassedQuizId, CancellationToken cancellationToken)
    {
        var passed = await PassedQuizIdsAsync(app.Id, cancellationToken);
        passed.Add(justPassedQuizId);
        var candidates = await AvailableQuizzesForJob(app.JobOpeningId, DateTime.UtcNow).Include(q => q.Questions).ToListAsync(cancellationToken);
        return candidates.Any(q => !passed.Contains(q.Id) && q.Questions.Any(x => x.IsActive && x.IsApproved));
    }

    private void Transition(JobApplication app, S next, Guid? changedBy, string? comment)
    {
        if (!Allowed.TryGetValue(app.Status, out var targets) || !targets.Contains(next))
            throw new InvalidOperationException($"An application cannot move from {app.Status} to {next}.");
        app.Status = next;
        app.UpdatedUtc = DateTime.UtcNow;
        db.StatusHistories.Add(new ApplicationStatusHistory { JobApplicationId = app.Id, Status = next, ChangedById = changedBy, Comment = comment });
    }

    private void Notify(Guid userId, string title, string message, string? link)
        => db.Notifications.Add(new Notification { UserId = userId, Title = title, Message = message.Length > 1000 ? message[..1000] : message, LinkUrl = link });

    private async Task NotifyRoleAsync(string role, string title, string message, string link, CancellationToken cancellationToken)
    {
        var userIds = await (from ur in db.UserRoles
                             join r in db.Roles on ur.RoleId equals r.Id
                             where r.Name == role
                             select ur.UserId).ToListAsync(cancellationToken);
        foreach (var id in userIds) Notify(id, title, message, link);
    }

    private void Audit(Guid? userId, string action, Guid applicationId, object? details)
        => db.AuditLogs.Add(new AuditLog
        {
            UserId = userId, Action = action, EntityName = nameof(JobApplication), EntityId = applicationId.ToString(),
            DetailsJson = details is null ? null : JsonSerializer.Serialize(details)
        });

    private static void RequireText(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException(message);
    }

    private static string Join(string prefix, string? comment) => string.IsNullOrWhiteSpace(comment) ? prefix : $"{prefix} {comment.Trim()}";
}
