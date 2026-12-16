using TalentAcquisition.Core;

namespace TalentAcquisition.Tests;

public sealed class PermissionTests
{
    [Fact]
    public void PermissionCodesAreUniqueAndCategorized()
    {
        Assert.Equal(AppPermissions.All.Count, AppPermissions.All.Select(x => x.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.All(AppPermissions.All, permission => Assert.False(string.IsNullOrWhiteSpace(permission.Category)));
    }

    [Fact]
    public void ExistingRolesHavePermissionDefaultsWithoutReplacingIdentityRoles()
    {
        Assert.Contains(AppRoles.SuperAdmin, AppRoles.All);
        Assert.Contains(AppRoles.HrDepartment, AppPermissions.RoleDefaults.Keys);
        Assert.Contains(AppPermissions.ApplicationsView, AppPermissions.RoleDefaults[AppRoles.HrDepartment]);
        Assert.Contains(AppPermissions.JobsView, AppPermissions.RoleDefaults[AppRoles.TalentAcquisition]);
        Assert.DoesNotContain(AppRoles.SuperAdmin, AppPermissions.RoleDefaults.Keys);
    }

    [Fact]
    public void RolePermissionUsesCompositeRoleAndPermissionKey()
    {
        var permissionId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var mapping = new RolePermission { RoleId = roleId, PermissionId = permissionId };
        Assert.Equal(roleId, mapping.RoleId);
        Assert.Equal(permissionId, mapping.PermissionId);
    }
}
