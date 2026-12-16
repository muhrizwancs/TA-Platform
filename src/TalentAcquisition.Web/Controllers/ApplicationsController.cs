using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

public sealed class ApplicationsController(
    IApplicationService applications,
    IHiringWorkflowService workflow,
    IEvaluationQueue evaluationQueue,
    ISecureFileStorage files,
    IJobService jobs,
    ILogger<ApplicationsController> logger,
    UserManager<ApplicationUser> users) : AppController(users)
{
    // ---------------------------------------------------------------- candidate (steps 2, 3, 4)
    [Authorize(Roles = AppRoles.Learners)]
    public async Task<IActionResult> Mine()
    {
        try
        {
            var all = await applications.GetForCandidateAsync(CurrentUserId, Ct);
            return View(new CandidateApplicationsModel(all.Where(x => !Pipeline.IsFinal(x.Status)).ToList(), all.Where(x => Pipeline.IsFinal(x.Status)).ToList()));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Loading applications failed for candidate {CandidateId}", CurrentUserId);
            FlashError("Your applications could not be loaded right now. Please try again in a moment.");
            return RedirectToAction("Index", "CandidateDashboard");
        }
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpGet]
    public async Task<IActionResult> Apply(Guid jobId)
    {
        var job = await applications.GetJobAsync(jobId, Ct);
        if (!IsAvailable(job)) return View("~/Views/Jobs/Unavailable.cshtml", new UnavailableJobModel { JobId = jobId });
        if (await applications.HasAppliedAsync(CurrentUserId, jobId, Ct))
        {
            FlashError("You have already applied for this job.");
            return RedirectToAction(nameof(Mine));
        }
        return View(new ApplyRequest { JobId = jobId, Job = job });
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Apply(ApplyRequest request)
    {
        request.Job = await applications.GetJobAsync(request.JobId, Ct);
        if (!IsAvailable(request.Job)) return View("~/Views/Jobs/Unavailable.cshtml", new UnavailableJobModel { JobId = request.JobId });
        if (request.Resume is null) ModelState.AddModelError(nameof(request.Resume), "Please upload your CV (PDF or DOCX).");
        if (!request.Consent) ModelState.AddModelError(nameof(request.Consent), "Please accept the privacy notice to submit your application.");
        if (!ModelState.IsValid) return View(request);

        StoredFile stored;
        try { stored = await files.SaveResumeAsync(request.Resume!, Ct); }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(nameof(request.Resume), ex.Message);
            return View(request);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Saving the CV failed for candidate {CandidateId}, job {JobId}", CurrentUserId, request.JobId);
            ModelState.AddModelError(nameof(request.Resume), "Your CV could not be stored right now. Please try again.");
            return View(request);
        }

        JobApplication application;
        try { application = await applications.SubmitAsync(CurrentUserId, request.JobId, request.CoverLetter, request.AdditionalInformation, stored, Ct, DateTime.UtcNow); }
        catch (InvalidOperationException ex)
        {
            await files.DeleteAsync(stored.StoragePath, Ct);
            ModelState.AddModelError(string.Empty, ex.Message);
            return View(request);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await files.DeleteAsync(stored.StoragePath, Ct);
            logger.LogError(ex, "Application submission failed for candidate {CandidateId}, job {JobId}", CurrentUserId, request.JobId);
            ModelState.AddModelError(string.Empty, "We could not submit your application. Please try again or contact the recruitment team.");
            return View(request);
        }

        // Step 4: the CV is scored in the background (AI or local matcher); the application page shows the result as soon as it is ready.
        evaluationQueue.Enqueue(application.Id);

        Flash("Your application was submitted. Your CV is being evaluated; this page updates automatically.");
        return RedirectToAction(nameof(Track), new { id = application.Id });
    }

    /// <summary>
    /// Candidate view of one application (current or historical). The lookup is restricted to the signed-in candidate and
    /// deliberately ignores the job's status, so applications for closed, archived or unpublished jobs stay reachable.
    /// </summary>
    [Authorize(Roles = AppRoles.Learners)]
    public async Task<IActionResult> Track(Guid id)
    {
        try
        {
            var application = await applications.GetCandidateApplicationAsync(id, CurrentUserId, Ct);
            return application is null ? NotFound() : View(ApplicationPageModel.From(application));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Loading application {ApplicationId} failed for candidate {CandidateId}", id, CurrentUserId);
            FlashError("This application could not be opened right now. Please try again in a moment.");
            return RedirectToAction(nameof(Mine));
        }
    }

    /// <summary>Streams the candidate's own CV from private storage (never from wwwroot).</summary>
    [Authorize(Roles = AppRoles.Learners)]
    public async Task<IActionResult> CandidateResume(Guid id)
    {
        var application = await applications.GetCandidateApplicationAsync(id, CurrentUserId, Ct);
        if (application?.Resume is null) return NotFound();
        try
        {
            var stream = await files.OpenReadAsync(application.Resume.StoragePath, Ct);
            if (stream is null)
            {
                logger.LogWarning("CV file missing from storage for application {ApplicationId} (path {Path})", id, application.Resume.StoragePath);
                FlashError("Your CV file could not be found in storage. Please contact the recruitment team.");
                return RedirectToAction(nameof(Track), new { id });
            }
            Response.Headers.CacheControl = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(stream, application.Resume.ContentType, application.Resume.OriginalFileName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading CV for application {ApplicationId} failed", id);
            FlashError("Your CV could not be opened right now. Please try again.");
            return RedirectToAction(nameof(Track), new { id });
        }
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost]
    public async Task<IActionResult> Withdraw(Guid id)
    {
        try
        {
            await workflow.WithdrawAsync(id, CurrentUserId, Ct);
            Flash("Application withdrawn. Your application history was preserved.");
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        return RedirectToAction(nameof(Track), new { id });
    }

    // ---------------------------------------------------------------- staff
    [Authorize(Roles = AppRoles.Staff)]
    public async Task<IActionResult> Index(Guid? jobId, ApplicationStatus? status, string? search, bool myQueue = false)
    {
        IReadOnlyCollection<ApplicationStatus>? statuses = null;
        if (status.HasValue) statuses = [status.Value];
        else if (myQueue) statuses = WorkQueues.For(AppRoles.All.Where(User.IsInRole)).ToList();

        var items = await applications.SearchAsync(jobId, statuses, search, await DepartmentScopeAsync(), Ct);
        var allJobs = await jobs.SearchAllAsync(null, Ct);
        return View(new ApplicationListModel(items, allJobs, jobId, status, search, myQueue));
    }

    [Authorize(Roles = AppRoles.Staff)]
    public async Task<IActionResult> Details(Guid id)
    {
        var application = await applications.GetAsync(id, null, Ct);
        if (application is null) return NotFound();
        if (!await CanViewAsync(application)) return Forbid();
        return View(ApplicationPageModel.From(application));
    }

    [Authorize(Roles = AppRoles.Staff)]
    public async Task<IActionResult> Resume(Guid id)
    {
        var application = await applications.GetAsync(id, null, Ct);
        if (application?.Resume is null) return NotFound();
        if (!await CanViewAsync(application)) return Forbid();
        var stream = await files.OpenReadAsync(application.Resume.StoragePath, Ct);
        return stream is null ? NotFound() : File(stream, application.Resume.ContentType, application.Resume.OriginalFileName);
    }

    /// <summary>Streams a candidate video to authorized staff (supports seeking).</summary>
    [Authorize(Roles = AppRoles.Staff)]
    public async Task<IActionResult> Video(Guid id)
    {
        var video = await applications.GetVideoAsync(id, Ct);
        if (video is null) return NotFound();
        if (!await CanViewAsync(video.JobApplication)) return Forbid();
        var stream = await files.OpenReadAsync(video.StoragePath, Ct);
        return stream is null ? NotFound() : File(stream, video.ContentType, enableRangeProcessing: true);
    }

    private static bool IsAvailable(JobOpening? job)
        => job is { Status: JobStatus.Published } && (!job.ClosingUtc.HasValue || job.ClosingUtc.Value >= DateTime.UtcNow);
}
