using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;
using TalentAcquisition.Web.Models;
using TalentAcquisition.Web.Authorization;

namespace TalentAcquisition.Web.Controllers;

/// <summary>The Super Admin creates and manages staff accounts (HR, Talent Acquisition, Management, Hiring Department).</summary>
[HasPermission(AppPermissions.UsersView)]
public sealed class UserManagementController(UserManager<ApplicationUser> users, RoleManager<IdentityRole<Guid>> roleManager, ApplicationDbContext db, ILogger<UserManagementController> logger) : AppController(users)
{
    public async Task<IActionResult> Index(string? search)
    {
        var query = UserManager.Users.Where(u => !u.IsDeleted).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(u => u.DisplayName.Contains(search) || u.Email!.Contains(search));
        var list = await query.OrderBy(u => u.DisplayName).Take(200).ToListAsync(Ct);

        var rows = new List<UserRow>();
        foreach (var user in list)
            rows.Add(new UserRow(user, (await UserManager.GetRolesAsync(user)).ToList(), await UserManager.IsLockedOutAsync(user)));
        ViewData["Search"] = search;
        return View(rows);
    }

    [HttpGet, HasPermission(AppPermissions.UsersAssignRoles)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var user = await FindManageableAsync(id);
        if (user is null) return NotFound();
        var role = (await UserManager.GetRolesAsync(user)).FirstOrDefault() ?? string.Empty;
        ViewBag.Roles = await AvailableRolesAsync();
        return View(new UserRoleForm { Id = id, Role = role, Department = user.Department });
    }

    [HttpPost, HasPermission(AppPermissions.UsersAssignRoles)]
    public async Task<IActionResult> Edit(UserRoleForm form)
    {
        var user = await FindManageableAsync(form.Id);
        var available = await AvailableRolesAsync();
        if (user is null) return NotFound();
        if (!available.Contains(form.Role, StringComparer.OrdinalIgnoreCase)) ModelState.AddModelError(nameof(form.Role), "Choose a valid role.");
        if (form.Role == AppRoles.HiringDepartment && string.IsNullOrWhiteSpace(form.Department)) ModelState.AddModelError(nameof(form.Department), "Department is required for a Hiring Department user.");
        if (!ModelState.IsValid) { ViewBag.Roles = available; return View(form); }
        var current = await UserManager.GetRolesAsync(user);
        var removed = await UserManager.RemoveFromRolesAsync(user, current);
        var added = removed.Succeeded ? await UserManager.AddToRoleAsync(user, form.Role) : removed;
        if (!added.Succeeded) { foreach (var error in added.Errors) ModelState.AddModelError(string.Empty, error.Description); ViewBag.Roles = available; return View(form); }
        user.Department = form.Role == AppRoles.HiringDepartment ? form.Department!.Trim() : null;
        await UserManager.UpdateAsync(user);
        await UserManager.UpdateSecurityStampAsync(user);
        Flash($"{user.DisplayName}'s role was updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet, HasPermission(AppPermissions.UsersCreate)]
    public async Task<IActionResult> Create()
    {
        ViewBag.Roles = await AvailableRolesAsync();
        return View(new StaffUserForm());
    }

    [HttpPost]
    [HasPermission(AppPermissions.UsersCreate)]
    public async Task<IActionResult> Create(StaffUserForm form)
    {
        var availableRoles = await AvailableRolesAsync();
        if (!availableRoles.Contains(form.Role, StringComparer.OrdinalIgnoreCase)) ModelState.AddModelError(nameof(form.Role), "Choose a valid role.");
        if (form.Role == AppRoles.HiringDepartment && string.IsNullOrWhiteSpace(form.Department))
            ModelState.AddModelError(nameof(form.Department), "Department is required for a Hiring Department user (they only see that department's jobs).");
        if (!ModelState.IsValid) { ViewBag.Roles = availableRoles; return View(form); }

        var user = new ApplicationUser
        {
            UserName = form.Email.Trim(), Email = form.Email.Trim(), EmailConfirmed = true, DisplayName = form.DisplayName.Trim(),
            Department = form.Role == AppRoles.HiringDepartment ? form.Department!.Trim() : null
        };
        var result = await UserManager.CreateAsync(user, form.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
            return View(form);
        }
        var roleResult = await UserManager.AddToRoleAsync(user, form.Role);
        if (!roleResult.Succeeded)
        {
            await UserManager.DeleteAsync(user);
            foreach (var error in roleResult.Errors) ModelState.AddModelError(string.Empty, error.Description);
            ViewBag.Roles = availableRoles;
            return View(form);
        }
        Flash($"{form.DisplayName} was created as {form.Role}. Share the temporary password securely.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<IReadOnlyList<string>> AvailableRolesAsync()
    {
        return await roleManager.Roles
            .Where(x => x.Name != AppRoles.SuperAdmin)
            .OrderBy(x => x.Name)
            .Select(x => x.Name!)
            .ToListAsync(Ct);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(Guid id)
    {
        var user = await FindManageableAsync(id);
        if (user is null) { FlashError("This account cannot be changed."); return RedirectToAction(nameof(Index)); }

        if (await UserManager.IsLockedOutAsync(user))
        {
            await UserManager.SetLockoutEndDateAsync(user, null);
            await UserManager.ResetAccessFailedCountAsync(user);
            Flash($"{user.DisplayName} can sign in again.");
        }
        else
        {
            await UserManager.SetLockoutEnabledAsync(user, true);
            await UserManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
            await UserManager.UpdateSecurityStampAsync(user);   // ends active sessions
            Flash($"{user.DisplayName} has been disabled.");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(Guid id, string newPassword)
    {
        var user = await FindManageableAsync(id);
        if (user is null) { FlashError("This account cannot be changed."); return RedirectToAction(nameof(Index)); }

        var token = await UserManager.GeneratePasswordResetTokenAsync(user);
        var result = await UserManager.ResetPasswordAsync(user, token, newPassword ?? string.Empty);
        if (result.Succeeded) Flash($"Password reset for {user.DisplayName}.");
        else FlashError(string.Join(" ", result.Errors.Select(e => e.Description)));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (id == CurrentUserId)
        {
            FlashError("You cannot delete your own account.");
            return RedirectToAction(nameof(Index));
        }

        var user = await FindManageableAsync(id);
        if (user is null)
        {
            FlashError("This account cannot be deleted. System administrators and already deleted accounts are protected.");
            return RedirectToAction(nameof(Index));
        }

        if (await UserManager.IsInRoleAsync(user, AppRoles.SuperAdmin))
        {
            FlashError("Super Admin accounts are protected and cannot be deleted.");
            return RedirectToAction(nameof(Index));
        }

        var hasRecruitmentHistory = await db.JobApplications.AnyAsync(x => x.CandidateId == id, Ct)
            || await db.TrainingProgresses.AnyAsync(x => x.UserId == id, Ct)
            || await db.Notifications.AnyAsync(x => x.UserId == id, Ct);

        user.IsDeleted = true;
        user.DeletedUtc = DateTime.UtcNow;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        user.SecurityStamp = Guid.NewGuid().ToString();

        try
        {
            var result = await UserManager.UpdateAsync(user);
            if (!result.Succeeded)
            {
                FlashError(string.Join(" ", result.Errors.Select(e => e.Description)));
                return RedirectToAction(nameof(Index));
            }

            logger.LogInformation("User {UserId} was soft-deleted by {AdminId}; historical records present: {HasRecruitmentHistory}", id, CurrentUserId, hasRecruitmentHistory);
            Flash($"{user.DisplayName} ({user.Email}) was deleted from active user management. Historical recruitment records were preserved.");
        }
        catch (DbUpdateConcurrencyException)
        {
            FlashError("The account changed while it was being deleted. Refresh the user list and try again.");
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Unable to soft-delete user {UserId}", id);
            FlashError("The account could not be deleted because the database rejected the operation.");
        }

        return RedirectToAction(nameof(Index));
    }

    /// <summary>Staff and candidates can be managed; the Super Admin (including yourself) cannot.</summary>
    private async Task<ApplicationUser?> FindManageableAsync(Guid id)
    {
        var user = await UserManager.FindByIdAsync(id.ToString());
        if (user is null || user.IsDeleted || await UserManager.IsInRoleAsync(user, AppRoles.SuperAdmin)) return null;
        return user;
    }
}
