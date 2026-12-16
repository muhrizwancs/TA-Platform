using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

[Authorize(Roles = AppRoles.Staff)]
public sealed class AdminDashboardController(IDashboardService dashboard, IApplicationService applications, UserManager<ApplicationUser> users) : AppController(users)
{
    public async Task<IActionResult> Index()
    {
        var statuses = WorkQueues.For(AppRoles.All.Where(User.IsInRole)).ToList();
        var queue = statuses.Count == 0
            ? Array.Empty<ApplicationListItem>()
            : (await applications.SearchAsync(null, statuses, null, await DepartmentScopeAsync(), Ct)).Take(10).ToArray();
        return View(new AdminDashboardModel(await dashboard.GetSummaryAsync(Ct), await dashboard.GetFunnelAsync(Ct), queue));
    }
}

[Authorize(Roles = AppRoles.Learners)]
public sealed class CandidateDashboardController(IApplicationService applications, INotificationService notifications, ITrainingService training, ILogger<CandidateDashboardController> logger, UserManager<ApplicationUser> users) : AppController(users)
{
    /// <summary>Every section loads independently: a failure in one is logged with its real exception and reported on the page instead of breaking the whole dashboard.</summary>
    public async Task<IActionResult> Index()
    {
        var warnings = new List<string>();
        var all = await LoadAsync(() => applications.GetForCandidateAsync(CurrentUserId, Ct), "applications", warnings, "Your applications could not be loaded right now. Please refresh; if this continues contact the recruitment team.");
        var alerts = await LoadAsync(() => notifications.GetRecentAsync(CurrentUserId, 5, Ct), "notifications", warnings, null);
        var hasLearning = User.IsInRole(AppRoles.Employee);
        if (!hasLearning) hasLearning = await LoadAsync(() => training.HasAccessAsync(CurrentUserId, Ct), "learning access", warnings, null);

        return View(new CandidateDashboardModel(
            all?.Where(x => !Pipeline.IsFinal(x.Status)).ToList() ?? [],
            all?.Where(x => Pipeline.IsFinal(x.Status)).ToList() ?? [],
            alerts ?? [], hasLearning, warnings));
    }

    private async Task<T?> LoadAsync<T>(Func<Task<T>> load, string section, List<string> warnings, string? userMessage)
    {
        try { return await load(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Candidate dashboard section '{Section}' failed for candidate {CandidateId}", section, CurrentUserId);
            if (userMessage is not null) warnings.Add(userMessage);
            return default;
        }
    }
}

[Authorize]
public sealed class NotificationsController(INotificationService notifications, UserManager<ApplicationUser> users) : AppController(users)
{
    public async Task<IActionResult> Index()
    {
        var items = await notifications.GetRecentAsync(CurrentUserId, 50, Ct);
        var view = View(items);
        await notifications.MarkAllReadAsync(CurrentUserId, Ct);   // the list above still shows which ones were new
        return view;
    }
}

[Authorize(Roles = AppRoles.Learners)]
public sealed class ProfileController(UserManager<ApplicationUser> users, IApplicationService applications) : AppController(users)
{
    /// <summary>Self-service export of everything stored about the signed-in person (JSON download).</summary>
    [HttpGet]
    public async Task<IActionResult> Export()
    {
        var data = await applications.ExportCandidateDataAsync(CurrentUserId, Ct);
        var json = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        Response.Headers.CacheControl = "private, no-store";
        return File(json, "application/json", $"my-data-{DateTime.UtcNow:yyyyMMdd}.json");
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await UserManager.GetUserAsync(User);
        return user is null ? Challenge() : View(user);
    }

    [HttpPost]
    public async Task<IActionResult> Index(string displayName, string? address, string? bio, string? phoneNumber)
    {
        var user = await UserManager.GetUserAsync(User);
        if (user is null) return Challenge();
        if (string.IsNullOrWhiteSpace(displayName)) { FlashError("Name is required."); return RedirectToAction(nameof(Index)); }
        user.DisplayName = displayName.Trim();
        user.Address = address?.Trim();
        user.Bio = bio?.Trim();
        user.PhoneNumber = phoneNumber?.Trim();
        await UserManager.UpdateAsync(user);
        Flash("Profile updated.");
        return RedirectToAction(nameof(Index));
    }
}
