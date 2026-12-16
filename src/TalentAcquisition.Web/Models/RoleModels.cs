using System.ComponentModel.DataAnnotations;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Models;

public sealed class RoleForm
{
    public Guid Id { get; set; }
    [Required, StringLength(100)] public string Name { get; set; } = string.Empty;
    [StringLength(1000)] public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public string[] Permissions { get; set; } = [];
}

public sealed record RoleRow(Guid Id, string Name, string? Description, bool IsActive, int UserCount, IReadOnlyList<string> PermissionNames);
