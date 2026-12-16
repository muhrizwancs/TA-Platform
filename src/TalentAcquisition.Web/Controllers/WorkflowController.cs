using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Helpers;

namespace TalentAcquisition.Web.Controllers;

/// <summary>Staff decisions for steps 4 (override), 6 (video review), 7, 8, 9, 10 and 12 (HR interview / reject).</summary>
public sealed class WorkflowController(IApplicationService applications, IHiringWorkflowService workflow, UserManager<ApplicationUser> users) : AppController(users)
{
    [Authorize(Roles = AppRoles.NoteWriters)]
    [HttpPost]
    public Task<IActionResult> AddNote(Guid id, string body)
        => Run(id, () => applications.AddNoteAsync(id, CurrentUserId, body, Ct), "Internal note added.");

    [Authorize(Roles = AppRoles.TaOrAdmin)]
    [HttpPost]
    public Task<IActionResult> OverrideResume(Guid id, bool proceed, string comment)
        => Run(id, () => workflow.OverrideResumeDecisionAsync(id, CurrentUserId, proceed, comment, Ct), proceed ? "Application moved forward." : "Application marked as not qualified.");

    [Authorize(Roles = AppRoles.VideoReviewers)]
    [HttpPost]
    public Task<IActionResult> ReviewVideo(Guid id, Guid videoId, VideoReviewDecision decision, string? comments)
        => Run(id, () => workflow.ReviewVideoAsync(videoId, CurrentUserId, decision, comments, Ct), "Video review saved.");

    [Authorize(Roles = AppRoles.TaOrAdmin)]
    [HttpPost]
    public Task<IActionResult> TaDecision(Guid id, bool proceed, string? comment)
        => Run(id, () => workflow.TaReviewDecisionAsync(id, CurrentUserId, proceed, comment, Ct), proceed ? "Approved for interview." : "Application rejected.");

    [Authorize(Roles = AppRoles.Staff)]
    [HttpPost]
    public Task<IActionResult> Schedule(Guid id, InterviewType type, InterviewMode mode, DateTime scheduledLocal, string? details)
    {
        // TA coordinates the hiring-department interview too; each department runs its own.
        var allowed = UiHelpers.CanRunInterview(User, type) || (type == InterviewType.HiringDepartment && User.IsInRole(AppRoles.TalentAcquisition));
        if (!allowed) return Task.FromResult<IActionResult>(Forbid());
        var utc = DateTime.SpecifyKind(scheduledLocal, DateTimeKind.Local).ToUniversalTime();
        return Run(id, () => workflow.ScheduleInterviewAsync(id, type, mode, utc, details, CurrentUserId, Ct), "Interview scheduled and the candidate was notified.");
    }

    [Authorize(Roles = AppRoles.Staff)]
    [HttpPost]
    public async Task<IActionResult> Feedback(Guid interviewId, bool recommend, int rating, string comments)
    {
        var interview = await applications.GetInterviewAsync(interviewId, Ct);
        if (interview is null) return NotFound();
        if (!UiHelpers.CanRunInterview(User, interview.Type)) return Forbid();
        return await Run(interview.JobApplicationId, () => workflow.RecordInterviewFeedbackAsync(interviewId, CurrentUserId, recommend, rating, comments, Ct), "Interview feedback saved.");
    }

    [Authorize(Roles = AppRoles.TaOrAdmin)]
    [HttpPost]
    public Task<IActionResult> ForwardToHr(Guid id, string? comment)
        => Run(id, () => workflow.ForwardToHrAsync(id, CurrentUserId, comment, Ct), "Approved and forwarded to HR. The candidate now has learning portal access.");

    [Authorize(Roles = AppRoles.Rejecters)]
    [HttpPost]
    public Task<IActionResult> Reject(Guid id, string reason)
        => Run(id, () => workflow.RejectAsync(id, CurrentUserId, reason, Ct), "Application rejected.");

    /// <summary>Common guard: the application must exist and be visible to the user; rule violations become flash errors.</summary>
    private async Task<IActionResult> Run(Guid applicationId, Func<Task> action, string successMessage)
    {
        var application = await applications.GetAsync(applicationId, null, Ct);
        if (application is null) return NotFound();
        if (!await CanViewAsync(application)) return Forbid();
        try
        {
            await action();
            Flash(successMessage);
        }
        catch (InvalidOperationException ex) { FlashError(ex.Message); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction("Details", "Applications", new { id = applicationId });
    }
}
