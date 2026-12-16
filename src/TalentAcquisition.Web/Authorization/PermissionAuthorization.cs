using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Web.Authorization;

public sealed class PermissionRequirement(string permission) : IAuthorizationRequirement
{
    public string Permission { get; } = permission;
}

public sealed class PermissionHandler(
    UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles,
    ApplicationDbContext db) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return;
        if (context.User.IsInRole(AppRoles.SuperAdmin))
        {
            context.Succeed(requirement);
            return;
        }

        var user = await users.GetUserAsync(context.User);
        if (user is null) return;
        var roleNames = await users.GetRolesAsync(user);
        var roleIds = new List<Guid>();
        foreach (var roleName in roleNames)
        {
            var role = await roles.FindByNameAsync(roleName);
            if (role is not null) roleIds.Add(role.Id);
        }

        var allowed = await db.RolePermissions
            .Where(x => roleIds.Contains(x.RoleId))
            .Join(db.Permissions, x => x.PermissionId, x => x.Id, (_, permission) => permission.Code)
            .AnyAsync(code => code == requirement.Permission);
        if (allowed) context.Succeed(requirement);
    }
}

 [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public HasPermissionAttribute(string permission) => Policy = permission;
}
