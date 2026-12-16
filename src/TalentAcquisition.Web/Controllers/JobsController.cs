using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

[AllowAnonymous]
public sealed class JobsController(IJobService jobs) : Controller
{
    public async Task<IActionResult> Index(string? search, string? department, string? location, string? employmentType, CancellationToken cancellationToken)
    {
        ViewData["Search"] = search; ViewData["Department"] = department; ViewData["Location"] = location; ViewData["EmploymentType"] = employmentType;
        return View(await jobs.SearchPublishedAsync(new JobSearchRequest(search, department, location, employmentType), cancellationToken));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(id, cancellationToken);
        if (job is null) return View("Unavailable", new UnavailableJobModel { JobId = id });
        if (job.Status != JobStatus.Published || job.ClosingUtc.HasValue && job.ClosingUtc.Value < DateTime.UtcNow)
            return View("Unavailable", new UnavailableJobModel { JobId = id });
        return View(job);
    }
}
