using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.Text;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

/// <summary>
/// The single place where quizzes are built. Wizard: (1) Create details -> (2) Add questions -> (3) Review -> Save as draft / Publish.
/// Quizzes are reusable: they exist on their own and are assigned to jobs from the job form.
/// Drafts are stored in the Quizzes table with IsActive = false and always stay reachable from the Quizzes list (Draft filter).
/// </summary>
[Authorize(Roles = AppRoles.TaOrAdmin)]
public sealed class QuizManagementController(IQuizService quizzes, IQuizQuestionExtractor extractor, ILogger<QuizManagementController> logger, UserManager<ApplicationUser> users) : AppController(users)
{
    // ------------------------------------------------------------------ list
    [HttpGet]
    public async Task<IActionResult> List(string? filter = null, string? search = null)
    {
        filter = (filter ?? "all").ToLowerInvariant();
        QuizState? state = filter switch { "published" => QuizState.Published, "draft" => QuizState.Draft, _ => null };
        var all = await quizzes.GetListAsync(null, search, Ct);
        var items = state is null ? all : all.Where(x => x.State == state).ToList();
        return View(new QuizListModel(items, filter is "published" or "draft" ? filter : "all", search, all.Count(x => x.State == QuizState.Published), all.Count(x => x.State == QuizState.Draft)));
    }

    /// <summary>Compatibility entry point of the old per-job quiz page: continue with the job's quiz, or start a new one.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(Guid jobId)
    {
        var quiz = jobId == Guid.Empty ? null : await quizzes.GetByJobAsync(jobId, Ct);
        return quiz is null ? RedirectToAction(nameof(Create)) : RedirectToAction(nameof(Questions), new { id = quiz.Id });
    }

    // ------------------------------------------------------------------ step 1: details
    [HttpGet]
    public IActionResult Create(string? returnUrl = null) => View("Details", new QuizDetailsForm { ReturnUrl = SafeReturn(returnUrl) });

    [HttpPost]
    public async Task<IActionResult> Create(QuizDetailsForm form)
    {
        form.ReturnUrl = SafeReturn(form.ReturnUrl);
        if (!ModelState.IsValid) return View("Details", form);
        try
        {
            var quiz = await quizzes.CreateDraftAsync(form.ToDetails(), Ct);
            Flash("Quiz saved as a draft. Now add its questions.");
            return RedirectToAction(nameof(Questions), new { id = quiz.Id, returnUrl = form.ReturnUrl });
        }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View("Details", form); }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, string? returnUrl = null)
    {
        var quiz = await quizzes.GetAsync(id, Ct);
        if (quiz is null || quiz.IsArchived) return NotFound();
        return View("Details", QuizDetailsForm.From(quiz, SafeReturn(returnUrl)));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(QuizDetailsForm form)
    {
        form.ReturnUrl = SafeReturn(form.ReturnUrl);
        if (!ModelState.IsValid) return View("Details", form);
        try
        {
            await quizzes.UpdateDetailsAsync(form.QuizId, form.ToDetails(), Ct);
            Flash("Quiz details saved.");
            return RedirectToAction(nameof(Questions), new { id = form.QuizId, returnUrl = form.ReturnUrl });
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View("Details", form); }
    }

    // ------------------------------------------------------------------ step 2: questions
    [HttpGet]
    public async Task<IActionResult> Questions(Guid id, Guid? edit = null, string? returnUrl = null)
    {
        var model = await BuildEditorAsync(id, edit, SafeReturn(returnUrl));
        return model is null ? NotFound() : View(model);
    }

    [HttpPost]
    public async Task<IActionResult> SaveQuestion(QuizQuestionForm form)
    {
        form.ReturnUrl = SafeReturn(form.ReturnUrl);
        if (!ModelState.IsValid) return await EditorWithErrorAsync(form);
        try
        {
            var draft = ToDraft(form);
            if (form.QuestionId == Guid.Empty) { await quizzes.AddQuestionAsync(form.QuizId, draft, Ct); Flash("Question added."); }
            else { await quizzes.UpdateQuestionAsync(form.QuestionId, draft, Ct); Flash("Question updated."); }
            return RedirectToAction(nameof(Questions), new { id = form.QuizId, returnUrl = form.ReturnUrl });
        }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return await EditorWithErrorAsync(form); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost]
    public async Task<IActionResult> DeleteQuestion(Guid quizId, Guid questionId, string? returnUrl)
    {
        try { Flash(await quizzes.DeleteQuestionAsync(questionId, Ct) ? "Question deleted." : "This question was already answered by candidates, so it was deactivated instead of deleted."); }
        catch (KeyNotFoundException) { FlashError("Question not found."); }
        return RedirectToAction(nameof(Questions), new { id = quizId, returnUrl = SafeReturn(returnUrl) });
    }

    [HttpPost]
    public async Task<IActionResult> MoveQuestion(Guid quizId, Guid questionId, int direction, string? returnUrl)
    {
        try { await quizzes.MoveQuestionAsync(questionId, direction, Ct); }
        catch (KeyNotFoundException) { FlashError("Question not found."); }
        return RedirectToAction(nameof(Questions), new { id = quizId, returnUrl = SafeReturn(returnUrl) });
    }

    [HttpPost]
    public async Task<IActionResult> ApprovePending(Guid quizId, string? returnUrl)
    {
        try
        {
            var approved = await quizzes.ApprovePendingQuestionsAsync(quizId, Ct);
            Flash(approved > 0 ? $"{approved} question(s) approved and activated." : "No complete pending questions to approve. Edit incomplete ones first.");
        }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction(nameof(Questions), new { id = quizId, returnUrl = SafeReturn(returnUrl) });
    }

    [HttpPost]
    public async Task<IActionResult> DuplicateQuestion(Guid quizId, Guid questionId, string? returnUrl)
    {
        try { await quizzes.DuplicateQuestionAsync(questionId, Ct); Flash("Question duplicated. The copy is inactive until you edit and activate it."); }
        catch (KeyNotFoundException) { FlashError("Question not found."); }
        return RedirectToAction(nameof(Questions), new { id = quizId, returnUrl = SafeReturn(returnUrl) });
    }

    // ------------------------------------------------------------------ step 3: review / save / publish
    [HttpGet]
    public async Task<IActionResult> Review(Guid id, string? returnUrl = null)
    {
        var model = await BuildEditorAsync(id, null, SafeReturn(returnUrl));
        return model is null ? NotFound() : View(model);
    }

    /// <summary>"Save Quiz": the quiz is already persisted as a draft after every step, so this simply confirms and returns to the draft list.</summary>
    [HttpPost]
    public async Task<IActionResult> SaveDraft(Guid id, string? returnUrl)
    {
        var quiz = await quizzes.GetAsync(id, Ct);
        if (quiz is null) return NotFound();
        Flash($"Quiz \"{quiz.Title}\" saved. It stays available under Quizzes → Draft until you publish it.");
        return RedirectToAction(nameof(List), new { filter = quiz.IsActive ? "published" : "draft" });
    }

    [HttpPost]
    public async Task<IActionResult> Publish(Guid id, string? returnUrl)
    {
        try { await quizzes.PublishAsync(id, Ct); Flash("Quiz published. It can now be assigned to jobs."); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction(nameof(Review), new { id, returnUrl = SafeReturn(returnUrl) });
    }

    [HttpPost]
    public async Task<IActionResult> Unpublish(Guid id, string? returnUrl)
    {
        try { await quizzes.UnpublishAsync(id, Ct); Flash("Quiz moved back to Draft."); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction(nameof(Review), new { id, returnUrl = SafeReturn(returnUrl) });
    }

    /// <summary>Soft delete: the quiz is archived and disappears from the normal lists; attempts and results are kept.</summary>
    [HttpPost]
    public async Task<IActionResult> DeleteQuiz(Guid quizId)
    {
        try { await quizzes.DeleteAsync(quizId, Ct); Flash("Quiz removed from the lists. Existing attempts and results are preserved."); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { FlashError("Quiz not found."); }
        return RedirectToAction(nameof(List));
    }

    // ------------------------------------------------------------------ bulk import
    [HttpGet]
    public IActionResult Template() => File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(QuizCsvImporter.Template)).ToArray(), "text/csv", "quiz-question-template.csv");

    /// <summary>CSV import is all-or-nothing: if any row is invalid nothing is stored and the first problems are listed with their line numbers.</summary>
    [HttpPost]
    public async Task<IActionResult> Import(QuizImportRequest request)
    {
        var back = RedirectToAction(nameof(Questions), new { id = request.QuizId, returnUrl = SafeReturn(request.ReturnUrl) });
        if (request.QuizId == Guid.Empty || request.File is null || request.File.Length == 0) { FlashError("Choose a CSV file to import."); return back; }
        if (!Path.GetExtension(request.File.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase)) { FlashError("Only .csv files can be imported. In Excel use File → Save As → CSV UTF-8."); return back; }
        if (request.File.Length > QuizCsvImporter.MaxBytes) { FlashError("The CSV file is larger than 2 MB."); return back; }

        string text;
        using (var reader = new StreamReader(request.File.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) text = await reader.ReadToEndAsync(Ct);
        var result = QuizCsvImporter.Parse(text);
        if (result.Errors.Count > 0)
        {
            var shown = result.Errors.Take(8).ToList();
            FlashError("Nothing was imported. " + string.Join(" ", shown) + (result.Errors.Count > shown.Count ? $" …and {result.Errors.Count - shown.Count} more problem(s)." : ""));
            return back;
        }
        try { await quizzes.AddImportedQuestionsAsync(request.QuizId, result.Rows.ToList(), Ct); Flash($"Imported {result.Rows.Count} question(s)."); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return back;
    }

    /// <summary>PDF extraction is never trusted blindly: complete questions are stored inactive + unapproved so HR must review and approve each in the editor.</summary>
    [HttpPost]
    public async Task<IActionResult> ImportPdf(PdfQuizImportRequest request)
    {
        var back = RedirectToAction(nameof(Questions), new { id = request.QuizId, returnUrl = SafeReturn(request.ReturnUrl) });
        if (request.QuizId == Guid.Empty || request.File is null || request.File.Length <= 0 || request.File.Length > 10 * 1024 * 1024 || !Path.GetExtension(request.File.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        { FlashError("Upload a PDF question file up to 10 MB."); return back; }
        try
        {
            await using var stream = request.File.OpenReadStream();
            var reviews = await extractor.ExtractAsync(stream, Ct);
            var stored = await quizzes.AddPendingReviewQuestionsAsync(request.QuizId, reviews.ToList(), Ct);
            var skipped = reviews.Count - stored;
            Flash($"Extracted {reviews.Count} questions; {stored} added for review (inactive until you approve them)." + (skipped > 0 ? $" {skipped} were incomplete and skipped." : ""));
        }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "PDF question extraction failed for quiz {QuizId}", request.QuizId);
            FlashError("The PDF could not be read. Use a text-based PDF in the documented format, or import a CSV instead.");
        }
        return back;
    }

    [HttpGet]
    public async Task<IActionResult> Attempts(Guid? quizId, Guid? jobId)
    {
        if (quizId.HasValue) return View(await quizzes.GetAttemptsForQuizAsync(quizId.Value, Ct));
        if (jobId.HasValue) return View(await quizzes.GetAttemptsAsync(jobId.Value, Ct));
        return RedirectToAction(nameof(List));
    }

    // ------------------------------------------------------------------ helpers
    private async Task<QuizEditorModel?> BuildEditorAsync(Guid id, Guid? editQuestionId, string? returnUrl)
    {
        var quiz = await quizzes.GetAsync(id, Ct);
        if (quiz is null) return null;
        var form = new QuizQuestionForm { QuizId = id, ReturnUrl = returnUrl };
        if (editQuestionId.HasValue && quiz.Questions.FirstOrDefault(q => q.Id == editQuestionId.Value) is { } existing) form = QuizQuestionForm.From(existing, returnUrl);
        var usable = quiz.Questions.Count(q => q.IsActive && q.IsApproved);
        return new QuizEditorModel
        {
            Quiz = quiz, State = quiz.State(usable), Form = form, ReturnUrl = returnUrl,
            PublishIssues = quiz.IsArchived ? [] : await quizzes.GetPublishIssuesAsync(id, Ct)
        };
    }

    private async Task<IActionResult> EditorWithErrorAsync(QuizQuestionForm form)
    {
        var model = await BuildEditorAsync(form.QuizId, null, form.ReturnUrl);
        if (model is null) return NotFound();
        return View("Questions", new QuizEditorModel { Quiz = model.Quiz, State = model.State, Form = form, PublishIssues = model.PublishIssues, ReturnUrl = model.ReturnUrl });
    }

    private static QuizQuestionDraft ToDraft(QuizQuestionForm f)
    {
        var options = f.Type == "TrueFalse" ? new[] { "True", "False" } : (f.Options ?? []);
        return new QuizQuestionDraft(f.Text, f.Type, options, f.CorrectOptions ?? [], f.Explanation, f.Category, f.Difficulty, f.Marks, 0, f.IsActive, f.IsApproved);
    }

    /// <summary>Only local URLs are accepted as return targets (prevents open redirects).</summary>
    private string? SafeReturn(string? url) => !string.IsNullOrWhiteSpace(url) && Url.IsLocalUrl(url) ? url : null;
}
