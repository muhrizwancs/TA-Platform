using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

/// <summary>Steps 11 and 13: built-in LMS for pre-onboarding (selected candidates) and continuous learning (employees).</summary>
[Authorize(Roles = AppRoles.Learners)]
public sealed class LearningController(ITrainingService training, IOptions<WorkflowOptions> options, UserManager<ApplicationUser> users) : AppController(users)
{
    public async Task<IActionResult> Index()
    {
        if (!await HasAccessAsync()) return View("NoAccess");
        return View(new LearningModel(await training.GetForUserAsync(CurrentUserId, Ct), options.Value.ExternalLmsUrl));
    }

    public async Task<IActionResult> Module(Guid id)
    {
        if (!await HasAccessAsync()) return View("NoAccess");
        var module = await training.GetModuleAsync(id, Ct);
        if (module is null) return NotFound();
        var items = await training.GetForUserAsync(CurrentUserId, Ct);
        ViewData["Completed"] = items.Any(i => i.Module.Id == id && i.Completed);
        return View(module);
    }

    [HttpPost]
    public async Task<IActionResult> Complete(Guid id)
    {
        if (!await HasAccessAsync()) return Forbid();
        try { await training.CompleteAsync(CurrentUserId, id, Ct); Flash("Module marked as completed."); }
        catch (KeyNotFoundException) { return NotFound(); }
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> HasAccessAsync() => User.IsInRole(AppRoles.Employee) || await training.HasAccessAsync(CurrentUserId, Ct);
}
