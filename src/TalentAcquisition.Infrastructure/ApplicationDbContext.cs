using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<JobOpening> JobOpenings => Set<JobOpening>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<ApplicationStatusHistory> StatusHistories => Set<ApplicationStatusHistory>();
    public DbSet<ApplicationNote> ApplicationNotes => Set<ApplicationNote>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<ResumeEvaluation> ResumeEvaluations => Set<ResumeEvaluation>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<JobQuizAssignment> JobQuizAssignments => Set<JobQuizAssignment>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<QuizAnswer> QuizAnswers => Set<QuizAnswer>();
    public DbSet<QuizIntegrityEvent> QuizIntegrityEvents => Set<QuizIntegrityEvent>();
    public DbSet<VideoSubmission> VideoSubmissions => Set<VideoSubmission>();
    public DbSet<VideoReview> VideoReviews => Set<VideoReview>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<InterviewFeedback> InterviewFeedbacks => Set<InterviewFeedback>();
    public DbSet<HiringApproval> HiringApprovals => Set<HiringApproval>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<LmsAccess> LmsAccesses => Set<LmsAccess>();
    public DbSet<TrainingModule> TrainingModules => Set<TrainingModule>();
    public DbSet<TrainingProgress> TrainingProgresses => Set<TrainingProgress>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RoleMetadata> RoleMetadata => Set<RoleMetadata>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        // Store enums as readable text in SQL Server.
        configurationBuilder.Properties<JobStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<ApplicationStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<EvaluationStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<VideoReviewDecision>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<InterviewType>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<InterviewMode>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<InterviewStatus>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<ApprovalDecision>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<OfferStatus>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SystemSetting>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(100).IsRequired();
            e.Property(x => x.Value).HasMaxLength(4000);
            e.HasIndex(x => x.Key).IsUnique();
        });

        // Optimistic concurrency on the records several people can edit at once.
        builder.Entity<JobApplication>().Property(x => x.RowVersion).IsRowVersion();
        builder.Entity<JobOpening>().Property(x => x.RowVersion).IsRowVersion();
        builder.Entity<Quiz>().Property(x => x.RowVersion).IsRowVersion();
        builder.Entity<Question>().Property(x => x.RowVersion).IsRowVersion();

        // Ids are assigned in code (Guid.NewGuid) - never let EF treat a preset key as "existing".
        foreach (var entityType in builder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)).ToList())
            builder.Entity(entityType.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Department).HasMaxLength(150);
            e.Property(x => x.Address).HasMaxLength(500);
            e.Property(x => x.Bio).HasMaxLength(2000);
            e.HasIndex(x => x.IsDeleted);
        });

        builder.Entity<RoleMetadata>(e =>
        {
            e.HasKey(x => x.RoleId);
            e.Property(x => x.Description).HasMaxLength(1000);
        });

        builder.Entity<Permission>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<RolePermission>(e =>
        {
            e.HasKey(x => new { x.RoleId, x.PermissionId });
            e.HasOne(x => x.Permission).WithMany(x => x.RolePermissions).HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.PermissionId);
        });

        builder.Entity<JobOpening>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Department).HasMaxLength(150).IsRequired();
            e.Property(x => x.EmploymentType).HasMaxLength(50).IsRequired();
            e.Property(x => x.Location).HasMaxLength(200).IsRequired();
            e.Property(x => x.RequiredSkills).HasMaxLength(1000);
            e.Property(x => x.VideoPrompt).HasMaxLength(1000);
            e.Property(x => x.MinMatchScore).HasPrecision(5, 2);
            e.HasIndex(x => new { x.Status, x.PublishedUtc });
        });

        builder.Entity<JobApplication>(e =>
        {
            e.HasIndex(x => new { x.JobOpeningId, x.CandidateId }).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Candidate).WithMany(x => x.Applications).HasForeignKey(x => x.CandidateId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ApplicationStatusHistory>(e =>
        {
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.HasIndex(x => new { x.JobApplicationId, x.ChangedUtc });
            e.HasOne(x => x.ChangedBy).WithMany().HasForeignKey(x => x.ChangedById).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ApplicationNote>(e =>
        {
            e.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            e.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Resume>(e =>
        {
            e.HasIndex(x => x.JobApplicationId).IsUnique();
            e.Property(x => x.OriginalFileName).HasMaxLength(260);
            e.Property(x => x.StoragePath).HasMaxLength(400);
            e.Property(x => x.ContentType).HasMaxLength(150);
        });

        builder.Entity<ResumeEvaluation>(e =>
        {
            e.HasIndex(x => x.ResumeId).IsUnique();
            e.Property(x => x.MatchScore).HasPrecision(5, 2);
            e.Property(x => x.ProviderName).HasMaxLength(100);
        });

        builder.Entity<Quiz>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Instructions).HasMaxLength(4000);
            e.Property(x => x.PassingPercentage).HasPrecision(5, 2);
            e.HasIndex(x => x.JobOpeningId);
            // Optional origin job (legacy ownership). Never cascade: quizzes and their history outlive jobs.
            e.HasOne(x => x.JobOpening).WithMany().HasForeignKey(x => x.JobOpeningId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.AssignedJobs).WithMany(x => x.Quizzes).UsingEntity<JobQuizAssignment>(
                right => right.HasOne(a => a.JobOpening).WithMany(j => j.QuizAssignments).HasForeignKey(a => a.JobOpeningId).OnDelete(DeleteBehavior.Cascade),
                left => left.HasOne(a => a.Quiz).WithMany(q => q.JobAssignments).HasForeignKey(a => a.QuizId).OnDelete(DeleteBehavior.Restrict),
                join =>
                {
                    join.HasKey(a => a.Id);
                    join.HasIndex(a => new { a.JobOpeningId, a.QuizId }).IsUnique();
                    join.HasIndex(a => a.QuizId);
                });
        });

        builder.Entity<Question>(e =>
        {
            e.Property(x => x.Text).HasMaxLength(1000).IsRequired();
            e.Property(x => x.QuestionType).HasMaxLength(30).IsRequired();
            e.Property(x => x.CorrectOptionIndicesJson).HasMaxLength(500).IsRequired();
            e.Property(x => x.Explanation).HasMaxLength(2000);
            e.Property(x => x.Marks).HasPrecision(8, 2);
            e.Property(x => x.Category).HasMaxLength(150);
            e.Property(x => x.Difficulty).HasMaxLength(20).IsRequired();
        });

        builder.Entity<QuizAttempt>(e =>
        {
            e.Property(x => x.ScorePercentage).HasPrecision(5, 2);
            e.HasOne(x => x.Quiz).WithMany(x => x.Attempts).HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.JobApplication).WithMany(x => x.QuizAttempts).HasForeignKey(x => x.JobApplicationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.JobApplicationId, x.QuizId, x.CompletedUtc });
        });

        builder.Entity<QuizAnswer>(e =>
        {
            e.HasOne(x => x.Question).WithMany().HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.QuizAttemptId, x.QuestionId }).IsUnique();
        });

        builder.Entity<QuizIntegrityEvent>(e =>
        {
            e.Property(x => x.EventType).HasMaxLength(50).IsRequired();
            e.HasIndex(x => new { x.QuizAttemptId, x.OccurredUtc });
            e.HasOne(x => x.QuizAttempt).WithMany().HasForeignKey(x => x.QuizAttemptId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<VideoSubmission>(e =>
        {
            e.HasIndex(x => x.JobApplicationId);
            e.Property(x => x.OriginalFileName).HasMaxLength(260);
            e.Property(x => x.StoragePath).HasMaxLength(400);
            e.Property(x => x.ContentType).HasMaxLength(150);
        });

        builder.Entity<VideoReview>(e =>
        {
            e.Property(x => x.Comments).HasMaxLength(2000);
            e.HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Interview>(e =>
        {
            e.Property(x => x.MeetingDetails).HasMaxLength(500);
            e.HasOne(x => x.ScheduledBy).WithMany().HasForeignKey(x => x.ScheduledById).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<InterviewFeedback>(e =>
        {
            e.Property(x => x.Comments).HasMaxLength(4000);
            e.HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<HiringApproval>(e =>
        {
            e.Property(x => x.Comments).HasMaxLength(2000);
            e.HasOne(x => x.Approver).WithMany().HasForeignKey(x => x.ApproverId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Offer>(e =>
        {
            e.HasIndex(x => x.JobApplicationId).IsUnique();
            e.Property(x => x.PositionTitle).HasMaxLength(200);
            e.Property(x => x.Compensation).HasMaxLength(500);
            e.Property(x => x.AdditionalTerms).HasMaxLength(4000);
            e.HasOne(x => x.IssuedBy).WithMany().HasForeignKey(x => x.IssuedById).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LmsAccess>(e =>
        {
            e.HasIndex(x => x.JobApplicationId).IsUnique();
            e.Property(x => x.ExternalUrl).HasMaxLength(500);
        });

        builder.Entity<TrainingModule>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(1000);
        });

        builder.Entity<TrainingProgress>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.TrainingModuleId }).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TrainingModule).WithMany().HasForeignKey(x => x.TrainingModuleId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Notification>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.Property(x => x.LinkUrl).HasMaxLength(300);
            e.HasIndex(x => new { x.UserId, x.ReadUtc });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.EntityName).HasMaxLength(100);
            e.Property(x => x.EntityId).HasMaxLength(100);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}
