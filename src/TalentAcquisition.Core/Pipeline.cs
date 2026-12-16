namespace TalentAcquisition.Core;

public sealed record PipelineStep(int Number, string Name, string Details, string Responsible, string Color);

/// <summary>Where an application sits on the 13-step flow. EndedAtStep is set when the process ended there.</summary>
public sealed record PipelineState(int CurrentStep, int? EndedAtStep);

/// <summary>The 13-step Talent Acquisition &amp; Hiring Process Flow (the project blueprint).</summary>
public static class Pipeline
{
    public static readonly IReadOnlyList<PipelineStep> Steps =
    [
        new(1, "Job Opening Posted", "Talent Acquisition (TA) department creates and posts a hiring position along with the job criteria.", "Talent Acquisition Department", "#0d2c5e"),
        new(2, "Candidates Apply & Register", "Candidates discover the opening and apply by registering through the portal.", "Candidates", "#1565c0"),
        new(3, "Resume/CV Upload", "After registration, candidates upload their Resumes/CVs through the portal.", "Candidates", "#00897b"),
        new(4, "AI Resume Evaluation", "AI instantly evaluates resumes against the job description. Match proceeds to the quiz; No Match ends the process.", "System (AI)", "#6a2c91"),
        new(5, "Online Quiz", "Candidates who pass the resume evaluation take an online quiz. Pass proceeds to video; Fail ends the process.", "Candidates", "#c28a00"),
        new(6, "Video Submission", "Candidates who pass the quiz record a 30 second to 1 minute video (predefined by management or self-introduction).", "Management Review", "#ef6c00"),
        new(7, "TA Department Review", "Results (resume, quiz, video) are reviewed by the Talent Acquisition team.", "Talent Acquisition Department", "#0d2c5e"),
        new(8, "Interview with TA (Virtual/Physical)", "TA aligns and conducts a virtual or physical interview with the candidate.", "Talent Acquisition Department", "#1565c0"),
        new(9, "Interview with Hiring Department", "After TA approval, the candidate is forwarded to the respective department (e.g., Call Center Head) for another interview.", "Hiring Department", "#2e7d32"),
        new(10, "Final Approval & Forward to HR", "After hiring department approval, TA processes the application and forwards the selected candidate to HR.", "Talent Acquisition Department", "#5e35b1"),
        new(11, "LMS Access (Pre-Onboarding)", "While HR conducts interviews and completes onboarding procedures, the candidate gets LMS access for trainings and quizzes.", "Talent Acquisition Department", "#b26a00"),
        new(12, "Offer Letter Extended", "HR completes the process, conducts a final interview (if any), and issues the official offer letter to the candidate.", "HR Department", "#00796b"),
        new(13, "Onboarding & Continuous Learning", "Candidate accepts the offer and continues using the portal for LMS, trainings, and future development.", "Employee (Portal & LMS)", "#ad1457"),
    ];

    public static int StepOf(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Submitted => 4,
        ApplicationStatus.NotQualifiedResume => 4,
        ApplicationStatus.QuizPending => 5,
        ApplicationStatus.NotQualifiedQuiz => 5,
        ApplicationStatus.VideoPending => 6,
        ApplicationStatus.TaReview => 7,
        ApplicationStatus.TaInterview => 8,
        ApplicationStatus.HiringInterview => 9,
        ApplicationStatus.FinalApproval => 10,
        ApplicationStatus.HrProcessing => 11,
        ApplicationStatus.OfferExtended => 12,
        ApplicationStatus.OfferDeclined => 12,
        ApplicationStatus.Onboarding => 13,
       ApplicationStatus.Withdrawn => 4,
        _ => 0
    };

    public static bool IsEnded(ApplicationStatus s) =>
        s is ApplicationStatus.NotQualifiedResume or ApplicationStatus.NotQualifiedQuiz
           or ApplicationStatus.OfferDeclined or ApplicationStatus.Rejected or ApplicationStatus.Withdrawn;

    /// <summary>No further staff action is possible.</summary>
    public static bool IsFinal(ApplicationStatus s) => IsEnded(s) || s == ApplicationStatus.Onboarding;

    /// <param name="historyChronological">Statuses from the status history, oldest first (needed to place a Rejected application).</param>
    public static PipelineState Resolve(ApplicationStatus status, IEnumerable<ApplicationStatus> historyChronological)
    {
        if (status == ApplicationStatus.Rejected)
        {
            var last = historyChronological.Where(x => x != ApplicationStatus.Rejected).Select(StepOf).DefaultIfEmpty(4).Last();
            if (last == 0) last = 4;
            return new PipelineState(last, last);
        }
        var step = StepOf(status);
        return new PipelineState(step, IsEnded(status) ? step : null);
    }
}

/// <summary>Which statuses need action from each staff role ("my work queue").</summary>
public static class WorkQueues
{
    public static IReadOnlyList<ApplicationStatus> For(IEnumerable<string> roles)
    {
        var set = new HashSet<ApplicationStatus>();
        foreach (var role in roles)
        {
            switch (role)
            {
                case AppRoles.SuperAdmin:
                    foreach (var s in Enum.GetValues<ApplicationStatus>().Where(x => !Pipeline.IsFinal(x))) set.Add(s);
                    break;
                case AppRoles.TalentAcquisition:
                    set.Add(ApplicationStatus.Submitted); set.Add(ApplicationStatus.TaReview);
                    set.Add(ApplicationStatus.TaInterview); set.Add(ApplicationStatus.FinalApproval);
                    break;
                case AppRoles.Management:
                    set.Add(ApplicationStatus.TaReview);
                    break;
                case AppRoles.HiringDepartment:
                    set.Add(ApplicationStatus.HiringInterview);
                    break;
                case AppRoles.HrDepartment:
                    set.Add(ApplicationStatus.HrProcessing); set.Add(ApplicationStatus.OfferExtended);
                    break;
            }
        }
        return set.ToList();
    }
}
