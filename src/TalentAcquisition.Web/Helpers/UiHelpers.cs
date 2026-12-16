using System.Security.Claims;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Helpers;

public static class UiHelpers
{
    public static string StatusLabel(ApplicationStatus status, bool forCandidate = false) => status switch
    {
        ApplicationStatus.Submitted => "AI evaluation",
        ApplicationStatus.NotQualifiedResume => "Not qualified (resume)",
        ApplicationStatus.QuizPending => "Online quiz",
        ApplicationStatus.NotQualifiedQuiz => "Not qualified (quiz)",
        ApplicationStatus.VideoPending => "Video submission",
        ApplicationStatus.TaReview => "TA review",
        ApplicationStatus.TaInterview => "TA interview",
        ApplicationStatus.HiringInterview => "Hiring dept. interview",
        ApplicationStatus.FinalApproval => "Final approval",
        ApplicationStatus.HrProcessing => "With HR",
        ApplicationStatus.OfferExtended => "Offer extended",
        ApplicationStatus.OfferDeclined => "Offer declined",
        ApplicationStatus.Onboarding => "Onboarding",
        ApplicationStatus.Rejected => forCandidate ? "Not selected" : "Rejected",
        ApplicationStatus.Withdrawn => "Withdrawn",
        _ => status.ToString()
    };

    public static string StatusBadge(ApplicationStatus status) => status switch
    {
        ApplicationStatus.NotQualifiedResume or ApplicationStatus.NotQualifiedQuiz or ApplicationStatus.Rejected or ApplicationStatus.OfferDeclined => "text-bg-danger",
        ApplicationStatus.Withdrawn => "text-bg-secondary",
        ApplicationStatus.Onboarding => "text-bg-success",
        ApplicationStatus.OfferExtended or ApplicationStatus.HrProcessing or ApplicationStatus.FinalApproval => "text-bg-info",
        ApplicationStatus.Submitted => "text-bg-secondary",
        _ => "text-bg-primary"
    };

    public static string TypeLabel(InterviewType type) => type switch
    {
        InterviewType.TalentAcquisition => "Talent Acquisition interview",
        InterviewType.HiringDepartment => "Hiring department interview",
        _ => "HR interview"
    };

    /// <summary>Who may schedule / give feedback for an interview type.</summary>
    public static bool CanRunInterview(ClaimsPrincipal user, InterviewType type)
    {
        if (user.IsInRole(AppRoles.SuperAdmin)) return true;
        return type switch
        {
            InterviewType.TalentAcquisition => user.IsInRole(AppRoles.TalentAcquisition),
            InterviewType.HiringDepartment => user.IsInRole(AppRoles.HiringDepartment),
            _ => user.IsInRole(AppRoles.HrDepartment)
        };
    }

    public static bool IsStaff(ClaimsPrincipal user) => AppRoles.Staff.Split(',').Any(user.IsInRole);

    public static string Skills(string? csv) => string.IsNullOrWhiteSpace(csv) ? "—" : csv;
}
