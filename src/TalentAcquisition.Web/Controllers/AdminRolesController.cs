using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;
using TalentAcquisition.Web.Authorization;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

[Route("Admin/Roles")]
[HasPermission(AppPermissions.RolesView)]
public sealed class AdminRolesController(RoleManager<IdentityRole<Guid>> roles, UserManager<ApplicationUser> users, ApplicationDbContext db, ILogger<AdminRolesController> logger) : Controller
{
    private static readonly HashSet<string> ProtectedRoles = [.. AppRoles.All];
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var identityRoles = await roles.Roles.OrderBy(x => x.Name).ToListAsync(HttpContext.RequestAborted);
        var permissionMap = await db.RolePermissions.Include(x => x.Permission).ToListAsync(HttpContext.RequestAborted);
        var result = new List<RoleRow>();
        foreach (var role in identityRoles)
        {
            var metadata = await db.RoleMetadata.FindAsync([role.Id], HttpContext.RequestAborted);
            result.Add(new RoleRow(role.Id, role.Name!, metadata?.Description, metadata?.IsActive ?? true, (await users.GetUsersInRoleAsync(role.Name!)).Count, permissionMap.Where(x => x.RoleId == role.Id).Select(x => x.Permission.Name).OrderBy(x => x).ToList()));
        }
        return View(result);
    }
    [HttpGet("Create"), HasPermission(AppPermissions.RolesManage)] public IActionResult Create() => RoleView(new RoleForm());
    [HttpGet("Edit/{id:guid}"), HasPermission(AppPermissions.RolesManage)] public async Task<IActionResult> Edit(Guid id)
    {
        var role = await roles.FindByIdAsync(id.ToString()); if (role is null) return NotFound();
        var metadata = await db.RoleMetadata.FindAsync([id], HttpContext.RequestAborted);
        var selected = await db.RolePermissions.Where(x => x.RoleId == id).Select(x => x.Permission.Code).ToArrayAsync(HttpContext.RequestAborted);
        return RoleView(new RoleForm { Id = id, Name = role.Name!, Description = metadata?.Description, IsActive = metadata?.IsActive ?? true, Permissions = selected });
    }
    [HttpPost("Save"), HasPermission(AppPermissions.RolesManage)] public async Task<IActionResult> Save(RoleForm form)
    {
        if (!ModelState.IsValid) return RoleView(form);
        if (form.Name.Equals(AppRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase) && !User.IsInRole(AppRoles.SuperAdmin)) { ModelState.AddModelError(nameof(form.Name), "Only a Super Admin may manage the Super Admin role."); return RoleView(form); }
        IdentityRole<Guid>? role;
        if (form.Id == Guid.Empty)
        {
            if (await roles.RoleExistsAsync(form.Name)) { ModelState.AddModelError(nameof(form.Name), "That role already exists."); return RoleView(form); }
            role = new IdentityRole<Guid>(form.Name.Trim()); var created = await roles.CreateAsync(role); if (!created.Succeeded) { AddErrors(created); return RoleView(form); }
        }
        else
        {
            role = await roles.FindByIdAsync(form.Id.ToString()); if (role is null) return NotFound();
            if (ProtectedRoles.Contains(role.Name!) && !string.Equals(role.Name, form.Name, StringComparison.Ordinal)) { ModelState.AddModelError(nameof(form.Name), "System roles cannot be renamed."); return RoleView(form); }
            if (!ProtectedRoles.Contains(role.Name!)) { role.Name = form.Name.Trim(); var updated = await roles.UpdateAsync(role); if (!updated.Succeeded) { AddErrors(updated); return RoleView(form); } }
        }
        var metadata = await db.RoleMetadata.FindAsync([role.Id], HttpContext.RequestAborted) ?? new RoleMetadata { RoleId = role.Id }; metadata.Description = form.Description?.Trim(); metadata.IsActive = form.IsActive; db.RoleMetadata.Update(metadata);
        var existing = await db.RolePermissions.Where(x => x.RoleId == role.Id).ToListAsync(HttpContext.RequestAborted); db.RolePermissions.RemoveRange(existing);
        var selectedCodes = form.Permissions ?? Array.Empty<string>();
        var permissions = await db.Permissions.Where(x => selectedCodes.Contains(x.Code)).ToListAsync(HttpContext.RequestAborted); db.RolePermissions.AddRange(permissions.Select(x => new RolePermission { RoleId = role.Id, PermissionId = x.Id }));
        await db.SaveChangesAsync(HttpContext.RequestAborted); logger.LogInformation("Role {Role} ({RoleId}) permissions changed by {User}", role.Name, role.Id, User.Identity?.Name); TempData["Success"] = $"Role {role.Name} saved."; return RedirectToAction(nameof(Index));
    }
    [HttpPost("Delete"), HasPermission(AppPermissions.RolesManage)] public async Task<IActionResult> Delete(Guid id)
    {
        var role = await roles.FindByIdAsync(id.ToString());
        if (role is null || ProtectedRoles.Contains(role.Name!)) { TempData["Error"] = "System roles cannot be deleted."; return RedirectToAction(nameof(Index)); }
        if ((await users.GetUsersInRoleAsync(role.Name!)).Count > 0) { TempData["Error"] = "Roles assigned to users cannot be deleted."; return RedirectToAction(nameof(Index)); }
        await roles.DeleteAsync(role); logger.LogInformation("Role {Role} deleted by {User}", role.Name, User.Identity?.Name); TempData["Success"] = $"Role {role.Name} deleted."; return RedirectToAction(nameof(Index));
    }
    private IActionResult RoleView(RoleForm form) { ViewData["Categories"] = AppPermissions.All.GroupBy(x => x.Category); return View("Edit", form); }
    private void AddErrors(IdentityResult result) { foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description); }
}
