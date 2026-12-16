namespace TalentAcquisition.Core;

public enum JobStatus { Draft, Published, Closed, Archived }
public enum QuizState { Draft, Published, Archived }

/// <summary>Pipeline stage of one application. Maps onto the 13-step blueprint (see Pipeline).</summary>
public enum ApplicationStatus
{
    Submitted,            // step 4  - AI resume evaluation running / awaiting manual evaluation
    NotQualifiedResume,   // step 4  - AI "No Match" (end)
    QuizPending,          // step 5  - online quiz
    NotQualifiedQuiz,     // step 5  - quiz failed (end)
    VideoPending,         // step 6  - 30s-1min video
    TaReview,             // step 7  - TA reviews resume + quiz + video
    TaInterview,          // step 8  - interview with TA
    HiringInterview,      // step 9  - interview with hiring department
    FinalApproval,        // step 10 - TA final approval, forward to HR
    HrProcessing,         // step 11 - LMS access while HR processes
    OfferExtended,        // step 12 - offer letter issued
    OfferDeclined,        // step 12 - candidate declined (end)
    Onboarding,           // step 13 - candidate accepted, onboarding and learning
    Rejected,             // rejected by staff at any active stage (end)
    Withdrawn             // withdrawn by the candidate (end)
}

public enum EvaluationStatus { Pending, Completed, Failed }
public enum VideoReviewDecision { Pending, Approved, Rejected }
public enum InterviewType { TalentAcquisition, HiringDepartment, Hr }
public enum InterviewMode { Virtual, Physical }
public enum InterviewStatus { Scheduled, Completed, Cancelled }
public enum ApprovalDecision { Pending, Approved, Rejected }
public enum OfferStatus { Issued, Accepted, Declined }
