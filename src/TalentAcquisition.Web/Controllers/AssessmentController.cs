using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Controllers;

[Authorize(Roles = AppRoles.Candidate)]
public sealed class AssessmentController(IHiringWorkflowService workflow, IApplicationService applications, ISecureFileStorage files, UserManager<ApplicationUser> users) : AppController(users)
{
    [HttpGet]
    public async Task<IActionResult> Quiz(Guid id)
    {
        try
        {
            var model = await workflow.StartQuizAsync(id, CurrentUserId, Ct);
            if (model is null) { FlashError("The quiz is not available for this application right now."); return RedirectToAction("Track", "Applications", new { id }); }
            return View(model);
        }
        catch (InvalidOperationException ex)
        {
            // e.g. the attempt limit was reached: show it on the application page instead of an unhandled exception.
            FlashError(ex.Message);
            return RedirectToAction("Track", "Applications", new { id });
        }
    }

    [HttpPost]
    public async Task<IActionResult> SubmitQuiz(Guid id)
    {
        var answers = new Dictionary<Guid, IReadOnlyList<int>>();
        foreach (var key in Request.Form.Keys.Where(k => k.StartsWith("q_", StringComparison.Ordinal)))
        {
            if (!Guid.TryParse(key[2..], out var questionId)) continue;
            var selected = Request.Form[key].SelectMany(x => (x ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries)).Where(x => int.TryParse(x, out _)).Select(int.Parse).Distinct().ToArray();
            answers[questionId] = selected;
        }
        try
        {
            var result = await workflow.SubmitQuizSelectionsAsync(id, CurrentUserId, answers, Ct);
            if (result.Passed) Flash($"Quiz passed with {result.ScorePercentage}% ({result.Correct}/{result.Total}). " + (result.HasMoreQuizzes ? "Another quiz is waiting for you." : "Next step: record your video."));
            else FlashError(result.TimedOut ? "The time limit was exceeded, so the quiz could not be accepted." : $"You scored {result.ScorePercentage}% ({result.Correct}/{result.Total}), which is below the passing score.");
        }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction("Track", "Applications", new { id });
    }

    [HttpPost]
    public async Task<IActionResult> SaveAnswer(Guid id, Guid questionId, int[] selectedOptions, int questionIndex)
    {
        try { await workflow.SaveQuizAnswerAsync(id, CurrentUserId, questionId, selectedOptions ?? [], questionIndex, Ct); return Json(new { ok = true }); }
        catch (InvalidOperationException ex) { return Json(new { ok = false, error = ex.Message }); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost]
    public async Task<IActionResult> Integrity(Guid id, string eventType)
    {
        try { await workflow.RecordQuizIntegrityEventAsync(id, CurrentUserId, eventType, Ct); return Json(new { ok = true }); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet]
    public async Task<IActionResult> Video(Guid id)
    {
        var application = await applications.GetAsync(id, CurrentUserId, Ct);
        if (application is null) return NotFound();
        if (application.Status != ApplicationStatus.VideoPending) { FlashError("A video is not requested for this application right now."); return RedirectToAction("Track", "Applications", new { id }); }
        return View(application);
    }

    [HttpPost]
    [RequestSizeLimit(60_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    public async Task<IActionResult> UploadVideo(Guid id, int durationSeconds, IFormFile? video)
    {
        if (video is null) return Json(new { ok = false, error = "No video was received." });
        StoredFile? stored = null;
        try
        {
            stored = await files.SaveVideoAsync(video, Ct);
            await workflow.SubmitVideoAsync(id, CurrentUserId, stored, durationSeconds, Ct);
            Flash("Your video was submitted. The Talent Acquisition team will review your application.");
            return Json(new { ok = true, redirect = Url.Action("Track", "Applications", new { id }) });
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            if (stored is not null) await files.DeleteAsync(stored.StoragePath, Ct);
            return Json(new { ok = false, error = ex.Message });
        }
    }
}
