using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

/// <summary>Step 1: Talent Acquisition creates and posts job openings together with the job criteria.</summary>
public sealed class JobManagementController(IJobService jobs, IQuizService quizzes, UserManager<ApplicationUser> users) : AppController(users)
{
    [Authorize(Roles = AppRoles.JobManagers)]
    public async Task<IActionResult> Index(string? search) => View(await jobs.SearchActiveAsync(search, Ct));

    [Authorize(Roles = AppRoles.JobManagers)]
    public async Task<IActionResult> History(string? search) => View(await jobs.SearchHistoryAsync(search, Ct));

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpGet]
    public async Task<IActionResult> Create() => View(await WithQuizzesAsync(new JobForm { ClosingDate = DateTime.Today.AddDays(30) }, null));

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public async Task<IActionResult> Create(JobForm form)
    {
        if (!ModelState.IsValid) return View(await WithQuizzesAsync(form, null));
        var job = await jobs.CreateAsync(form.ToEntity(), Ct);
        try
        {
            await jobs.SetQuizAssignmentsAsync(job.Id, form.SelectedQuizIds ?? [], Ct);
        }
        catch (InvalidOperationException ex)
        {
            // The job itself is saved (as a draft); only the quiz selection was rejected, so continue on the edit page instead of losing the input.
            FlashError("The job was saved as a draft, but its quiz selection could not be applied: " + ex.Message);
            return RedirectToAction(nameof(Edit), new { id = job.Id });
        }
        Flash("Job details saved as a draft. Review it before publishing.");
        return RedirectToAction(nameof(Review), new { id = job.Id });
    }

    /// <summary>The separate "assign quiz" page was folded into the job form; old links land on the edit page.</summary>
    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpGet]
    public IActionResult AssignQuiz(Guid id) => RedirectToAction(nameof(Edit), new { id });

    /// <summary>Live list of published quizzes for the job form's picker (refreshed after a quiz is created in another tab).</summary>
    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpGet]
    public async Task<IActionResult> AvailableQuizzes()
    {
        Response.Headers.CacheControl = "no-store";
        return Json((await quizzes.GetPublishedAsync(Ct)).Select(ToChoice));
    }

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpGet]
    public async Task<IActionResult> Review(Guid id)
    {
        var job = await jobs.GetForWorkflowAsync(id, Ct);
        if (job is null) return NotFound();
        return View(new JobWorkflowModel
        {
            Job = job,
            AvailableQuizzes = await quizzes.GetPublishedAsync(Ct),
            SelectedQuizIds = job.Quizzes.Select(x => x.Id).ToList()
        });
    }

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public async Task<IActionResult> PublishWorkflow(Guid id)
    {
        var job = await jobs.GetForWorkflowAsync(id, Ct);
        if (job is null) return NotFound();
        if (job.Status == JobStatus.Published) { Flash("This job is already published."); return RedirectToAction(nameof(Index)); }
        if (job.Status != JobStatus.Draft) { FlashError($"A {job.Status.ToString().ToLowerInvariant()} job cannot be published from here. Use Reactivate in Job management."); return RedirectToAction(nameof(Index)); }
        // JobService.PublishAsync is the single authority on quiz readiness (it queries the database directly).
        try { await jobs.PublishAsync(id, Ct); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); return RedirectToAction(nameof(Review), new { id }); }
        Flash("Job published and made available to candidates.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id)
    {
        var job = await jobs.GetForWorkflowAsync(id, Ct);   // includes the assigned quizzes so the selection is pre-filled
        if (job is null) return NotFound();
        return View(await WithQuizzesAsync(JobForm.From(job), job));
    }

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public async Task<IActionResult> Edit(Guid id, JobForm form)
    {
        if (id != form.Id) return BadRequest();
        if (!ModelState.IsValid) return View(await WithQuizzesAsync(form, await jobs.GetForWorkflowAsync(id, Ct)));
        try { await jobs.UpdateAsync(form.ToEntity(), Ct); await jobs.SetQuizAssignmentsAsync(id, form.SelectedQuizIds ?? [], Ct); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { ModelState.AddModelError(string.Empty, ex.Message); return View(await WithQuizzesAsync(form, await jobs.GetForWorkflowAsync(id, Ct))); }
        // Only a draft continues to "Review & publish"; a job that is already live (or closed) goes straight back to the list.
        var status = (await jobs.GetForWorkflowAsync(id, Ct))?.Status ?? JobStatus.Draft;
        if (status == JobStatus.Draft) { Flash("Job updated. Review it before publishing."); return RedirectToAction(nameof(Review), new { id }); }
        Flash("Job and quiz assignments updated.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public Task<IActionResult> Publish(Guid id) => ChangeStatus(id, jobs.PublishAsync, "Job published.");

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public Task<IActionResult> Unpublish(Guid id) => ChangeStatus(id, jobs.UnpublishAsync, "Job moved back to draft.");

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public Task<IActionResult> Close(Guid id) => ChangeStatus(id, jobs.CloseAsync, "Job closed.");

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public Task<IActionResult> Archive(Guid id) => ChangeStatus(id, jobs.ArchiveAsync, "Job archived and moved to history.");

    [Authorize(Roles = AppRoles.JobManagers)]
    [HttpPost]
    public Task<IActionResult> Reactivate(Guid id) => ChangeStatus(id, jobs.ReactivateAsync, "Job reactivated and published.");

    // Step 6: management defines the video instruction candidates answer.
    [Authorize(Roles = AppRoles.VideoReviewers)]
    [HttpGet]
    public async Task<IActionResult> Prompts() => View(await jobs.SearchAllAsync(null, Ct));

    [Authorize(Roles = AppRoles.VideoReviewers)]
    [HttpPost]
    public async Task<IActionResult> SavePrompt(Guid id, string prompt)
    {
        try { await jobs.UpdateVideoPromptAsync(id, prompt, Ct); Flash("Video instruction saved."); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction(nameof(Prompts));
    }

    private async Task<IActionResult> ChangeStatus(Guid id, Func<Guid, CancellationToken, Task> action, string message)
    {
        try { await action(id, Ct); Flash(message); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        return RedirectToAction(nameof(Index));
    }

    private async Task<JobForm> WithQuizzesAsync(JobForm form, JobOpening? job)
    {
        var published = await quizzes.GetPublishedAsync(Ct);
        var selected = form.SelectedQuizIds?.Where(x => x != Guid.Empty).Distinct().ToList() ?? [];
        form.SelectedQuizIds = selected;
        form.AvailableQuizzes = published.Select(ToChoice).ToList();

        // Show every selected quiz, even one that is no longer published, so it can be inspected and removed.
        var all = (await quizzes.GetAllAsync(Ct)).ToDictionary(x => x.Id);
        var assigned = job?.Quizzes.ToDictionary(x => x.Id) ?? [];
        var chosen = new List<QuizChoice>();
        foreach (var id in selected)
        {
            if (all.TryGetValue(id, out var view)) chosen.Add(ToChoice(view));
            else if (assigned.TryGetValue(id, out var quiz))
                chosen.Add(new QuizChoice(quiz.Id, quiz.Title, quiz.Description, quiz.Questions.Count(x => x.IsActive && x.IsApproved), quiz.TimeLimitMinutes, quiz.IsArchived ? "Archived" : "Draft"));
        }
        form.SelectedQuizzes = chosen;
        form.CanCreateQuizzes = User.IsInRole(AppRoles.SuperAdmin) || User.IsInRole(AppRoles.TalentAcquisition);
        return form;
    }

    private static QuizChoice ToChoice(QuizManagementView x) => new(x.Id, x.Title, x.Description, x.QuestionCount, x.TimeLimitMinutes, x.State.ToString());
}
