using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Controllers;

/// <summary>Shared helpers: current user, flash messages and department scoping for hiring-department staff.</summary>
public abstract class AppController(UserManager<ApplicationUser> userManager) : Controller
{
    protected UserManager<ApplicationUser> UserManager => userManager;
    protected CancellationToken Ct => HttpContext.RequestAborted;
    protected Guid CurrentUserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    protected void Flash(string message) => TempData["Success"] = message;
    protected void FlashError(string message) => TempData["Error"] = message;

    /// <summary>
    /// Hiring-department users only see applications for jobs in their own department.
    /// Returns null when no restriction applies; a non-matching value when the user has no department assigned.
    /// </summary>
    protected async Task<string?> DepartmentScopeAsync()
    {
        var unrestricted = User.IsInRole(AppRoles.SuperAdmin) || User.IsInRole(AppRoles.TalentAcquisition)
                           || User.IsInRole(AppRoles.HrDepartment) || User.IsInRole(AppRoles.Management);
        if (unrestricted || !User.IsInRole(AppRoles.HiringDepartment)) return null;
        var user = await userManager.GetUserAsync(User);
        return string.IsNullOrWhiteSpace(user?.Department) ? "__no_department__" : user.Department;
    }

    protected async Task<bool> CanViewAsync(JobApplication application)
    {
        var scope = await DepartmentScopeAsync();
        return scope is null || string.Equals(scope, application.JobOpening.Department, StringComparison.OrdinalIgnoreCase);
    }
}
