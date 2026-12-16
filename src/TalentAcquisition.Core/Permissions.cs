namespace TalentAcquisition.Core;

public sealed class Permission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ICollection<RolePermission> RolePermissions { get; set; } = [];
}

public sealed class RoleMetadata
{
    public Guid RoleId { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public Permission Permission { get; set; } = null!;
    public DateTime GrantedUtc { get; set; } = DateTime.UtcNow;
}

public static class AppPermissions
{
    public const string DashboardView = "Dashboard.View";
    public const string DashboardReports = "Dashboard.Reports";
    public const string JobsView = "Jobs.View";
    public const string JobsCreate = "Jobs.Create";
    public const string JobsEdit = "Jobs.Edit";
    public const string JobsDelete = "Jobs.Delete";
    public const string JobsPublish = "Jobs.Publish";
    public const string CandidatesView = "Candidates.View";
    public const string CandidatesDetails = "Candidates.Details";
    public const string CandidatesEdit = "Candidates.Edit";
    public const string ApplicationsView = "Applications.View";
    public const string ApplicationsReview = "Applications.Review";
    public const string ApplicationsStatus = "Applications.Status";
    public const string ApplicationsOverrideAts = "Applications.OverrideATS";
    public const string InterviewsView = "Interviews.View";
    public const string InterviewsSchedule = "Interviews.Schedule";
    public const string InterviewsFeedback = "Interviews.Feedback";
    public const string UsersView = "Users.View";
    public const string UsersCreate = "Users.Create";
    public const string UsersEdit = "Users.Edit";
    public const string UsersAssignRoles = "Users.AssignRoles";
    public const string RolesView = "Roles.View";
    public const string RolesManage = "Roles.Manage";
    public const string PermissionsAssign = "Permissions.Assign";
    public const string SystemSettings = "System.Settings";

    public static readonly IReadOnlyList<PermissionDefinition> All =
    [
        new(DashboardView, "View Dashboard", "Dashboard"), new(DashboardReports, "View Reports", "Dashboard"),
        new(JobsView, "View Open Roles", "Recruitment"), new(JobsCreate, "Create Job", "Recruitment"), new(JobsEdit, "Edit Job", "Recruitment"), new(JobsDelete, "Delete Job", "Recruitment"), new(JobsPublish, "Publish Job", "Recruitment"),
        new(CandidatesView, "View Candidates", "Candidates"), new(CandidatesDetails, "View Candidate Details", "Candidates"), new(CandidatesEdit, "Edit Candidate Information", "Candidates"),
        new(ApplicationsView, "View Applications", "Applications"), new(ApplicationsReview, "Review Applications", "Applications"), new(ApplicationsStatus, "Change Application Status", "Applications"), new(ApplicationsOverrideAts, "Override ATS Decision", "Applications"),
        new(InterviewsView, "View Interviews", "Interviews"), new(InterviewsSchedule, "Schedule Interviews", "Interviews"), new(InterviewsFeedback, "Submit Interview Feedback", "Interviews"),
        new(UsersView, "View Users", "Users"), new(UsersCreate, "Create Users", "Users"), new(UsersEdit, "Edit Users", "Users"), new(UsersAssignRoles, "Assign Roles", "Users"),
        new(RolesView, "View Roles", "Administration"), new(RolesManage, "Manage Roles", "Administration"), new(PermissionsAssign, "Assign Permissions", "Administration"), new(SystemSettings, "Manage System Settings", "Administration")
    ];

    public static readonly IReadOnlyDictionary<string, string[]> RoleDefaults = new Dictionary<string, string[]>
    {
        [AppRoles.HrDepartment] = [DashboardView, JobsView, JobsCreate, JobsEdit, JobsPublish, CandidatesView, CandidatesDetails, ApplicationsView, ApplicationsReview, ApplicationsStatus, InterviewsView, InterviewsSchedule, InterviewsFeedback],
        [AppRoles.TalentAcquisition] = All.Where(x => x.Category is "Dashboard" or "Recruitment" or "Candidates" or "Applications" or "Interviews").Select(x => x.Code).ToArray(),
        [AppRoles.Management] = [DashboardView, DashboardReports, JobsView, CandidatesView, CandidatesDetails, ApplicationsView, InterviewsView, InterviewsFeedback],
        [AppRoles.HiringDepartment] = [DashboardView, JobsView, CandidatesView, CandidatesDetails, ApplicationsView, ApplicationsReview, InterviewsView, InterviewsFeedback],
        [AppRoles.Candidate] = [JobsView],
        [AppRoles.Employee] = [DashboardView]
    };
}

public sealed record PermissionDefinition(string Code, string Name, string Category, string? Description = null);
