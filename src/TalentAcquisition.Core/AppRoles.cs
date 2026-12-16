namespace TalentAcquisition.Core;

public static class AppRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string HrDepartment = "HrDepartment";
    public const string TalentAcquisition = "TalentAcquisition";
    public const string Management = "Management";
    public const string HiringDepartment = "HiringDepartment";
    public const string Candidate = "Candidate";
    public const string Employee = "Employee";

    public const string Staff = SuperAdmin + "," + HrDepartment + "," + TalentAcquisition + "," + Management + "," + HiringDepartment;
    public const string TaOrAdmin = SuperAdmin + "," + TalentAcquisition;
    public const string JobManagers = SuperAdmin + "," + TalentAcquisition + "," + HrDepartment;
    public const string NoteWriters = SuperAdmin + "," + TalentAcquisition + "," + HrDepartment + "," + HiringDepartment;
    public const string VideoReviewers = SuperAdmin + "," + TalentAcquisition + "," + Management;
    public const string Rejecters = SuperAdmin + "," + TalentAcquisition + "," + HrDepartment;
    public const string Learners = Candidate + "," + Employee;

    public static readonly string[] All =
        [SuperAdmin, HrDepartment, TalentAcquisition, Management, HiringDepartment, Candidate, Employee];
}
