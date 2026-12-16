IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] uniqueidentifier NOT NULL,
        [DisplayName] nvarchar(200) NOT NULL,
        [Department] nvarchar(150) NULL,
        [Address] nvarchar(500) NULL,
        [Bio] nvarchar(2000) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [JobOpenings] (
        [Id] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Department] nvarchar(150) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [Responsibilities] nvarchar(max) NOT NULL,
        [EligibilityCriteria] nvarchar(max) NOT NULL,
        [RequiredSkills] nvarchar(1000) NOT NULL,
        [EmploymentType] nvarchar(50) NOT NULL,
        [Location] nvarchar(200) NOT NULL,
        [VacancyCount] int NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [PublishedUtc] datetime2 NULL,
        [ClosingUtc] datetime2 NULL,
        [MinMatchScore] decimal(5,2) NOT NULL,
        [VideoPrompt] nvarchar(1000) NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_JobOpenings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Permissions] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(100) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Category] nvarchar(100) NOT NULL,
        [Description] nvarchar(max) NULL,
        CONSTRAINT [PK_Permissions] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [RoleMetadata] (
        [RoleId] uniqueidentifier NOT NULL,
        [Description] nvarchar(1000) NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_RoleMetadata] PRIMARY KEY ([RoleId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [TrainingModules] (
        [Id] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Category] nvarchar(100) NOT NULL,
        [Description] nvarchar(1000) NOT NULL,
        [Body] nvarchar(max) NOT NULL,
        [DurationMinutes] int NOT NULL,
        [SortOrder] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_TrainingModules] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] uniqueidentifier NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] uniqueidentifier NOT NULL,
        [RoleId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] uniqueidentifier NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NULL,
        [Action] nvarchar(100) NOT NULL,
        [EntityName] nvarchar(100) NOT NULL,
        [EntityId] nvarchar(100) NULL,
        [DetailsJson] nvarchar(max) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AuditLogs_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Notifications] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Message] nvarchar(1000) NOT NULL,
        [LinkUrl] nvarchar(300) NULL,
        [ReadUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [JobApplications] (
        [Id] uniqueidentifier NOT NULL,
        [JobOpeningId] uniqueidentifier NOT NULL,
        [CandidateId] uniqueidentifier NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [AppliedUtc] datetime2 NOT NULL,
        [CoverLetter] nvarchar(max) NULL,
        [AdditionalInformation] nvarchar(max) NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_JobApplications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_JobApplications_AspNetUsers_CandidateId] FOREIGN KEY ([CandidateId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_JobApplications_JobOpenings_JobOpeningId] FOREIGN KEY ([JobOpeningId]) REFERENCES [JobOpenings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Quizzes] (
        [Id] uniqueidentifier NOT NULL,
        [JobOpeningId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [PassingPercentage] decimal(5,2) NOT NULL,
        [TimeLimitMinutes] int NOT NULL,
        [IsActive] bit NOT NULL,
        [ShuffleQuestions] bit NOT NULL,
        [ShuffleOptions] bit NOT NULL,
        [FocusWarningThreshold] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Quizzes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Quizzes_JobOpenings_JobOpeningId] FOREIGN KEY ([JobOpeningId]) REFERENCES [JobOpenings] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [RolePermissions] (
        [RoleId] uniqueidentifier NOT NULL,
        [PermissionId] uniqueidentifier NOT NULL,
        [GrantedUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleId], [PermissionId]),
        CONSTRAINT [FK_RolePermissions_Permissions_PermissionId] FOREIGN KEY ([PermissionId]) REFERENCES [Permissions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [TrainingProgresses] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TrainingModuleId] uniqueidentifier NOT NULL,
        [CompletedUtc] datetime2 NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_TrainingProgresses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TrainingProgresses_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_TrainingProgresses_TrainingModules_TrainingModuleId] FOREIGN KEY ([TrainingModuleId]) REFERENCES [TrainingModules] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [ApplicationNotes] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [AuthorId] uniqueidentifier NOT NULL,
        [Body] nvarchar(4000) NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_ApplicationNotes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ApplicationNotes_AspNetUsers_AuthorId] FOREIGN KEY ([AuthorId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ApplicationNotes_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [HiringApprovals] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [ApproverId] uniqueidentifier NOT NULL,
        [Decision] nvarchar(30) NOT NULL,
        [Comments] nvarchar(2000) NULL,
        [DecidedUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_HiringApprovals] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_HiringApprovals_AspNetUsers_ApproverId] FOREIGN KEY ([ApproverId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_HiringApprovals_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Interviews] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [Type] nvarchar(30) NOT NULL,
        [Mode] nvarchar(30) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [ScheduledUtc] datetime2 NOT NULL,
        [MeetingDetails] nvarchar(500) NULL,
        [ScheduledById] uniqueidentifier NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Interviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Interviews_AspNetUsers_ScheduledById] FOREIGN KEY ([ScheduledById]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Interviews_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [LmsAccesses] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [ExternalUrl] nvarchar(500) NOT NULL,
        [AuthorizedUtc] datetime2 NOT NULL,
        [RevokedUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_LmsAccesses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LmsAccesses_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Offers] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [PositionTitle] nvarchar(200) NOT NULL,
        [StartDate] datetime2 NOT NULL,
        [Compensation] nvarchar(500) NOT NULL,
        [AdditionalTerms] nvarchar(4000) NULL,
        [IssuedById] uniqueidentifier NOT NULL,
        [IssuedUtc] datetime2 NOT NULL,
        [ExpiresUtc] datetime2 NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [RespondedUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Offers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Offers_AspNetUsers_IssuedById] FOREIGN KEY ([IssuedById]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Offers_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Resumes] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [OriginalFileName] nvarchar(260) NOT NULL,
        [StoragePath] nvarchar(400) NOT NULL,
        [ContentType] nvarchar(150) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Resumes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Resumes_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [StatusHistories] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [ChangedById] uniqueidentifier NULL,
        [Comment] nvarchar(2000) NULL,
        [ChangedUtc] datetime2 NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_StatusHistories] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StatusHistories_AspNetUsers_ChangedById] FOREIGN KEY ([ChangedById]) REFERENCES [AspNetUsers] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_StatusHistories_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [VideoSubmissions] (
        [Id] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [OriginalFileName] nvarchar(260) NOT NULL,
        [StoragePath] nvarchar(400) NOT NULL,
        [ContentType] nvarchar(150) NOT NULL,
        [FileSizeBytes] bigint NOT NULL,
        [DurationSeconds] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_VideoSubmissions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_VideoSubmissions_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [Questions] (
        [Id] uniqueidentifier NOT NULL,
        [QuizId] uniqueidentifier NOT NULL,
        [Text] nvarchar(1000) NOT NULL,
        [OptionsJson] nvarchar(max) NOT NULL,
        [CorrectOptionIndex] int NOT NULL,
        [QuestionType] nvarchar(30) NOT NULL,
        [CorrectOptionIndicesJson] nvarchar(500) NOT NULL,
        [Explanation] nvarchar(2000) NULL,
        [Marks] decimal(8,2) NOT NULL,
        [Category] nvarchar(150) NULL,
        [SortOrder] int NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_Questions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Questions_Quizzes_QuizId] FOREIGN KEY ([QuizId]) REFERENCES [Quizzes] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [QuizAttempts] (
        [Id] uniqueidentifier NOT NULL,
        [QuizId] uniqueidentifier NOT NULL,
        [JobApplicationId] uniqueidentifier NOT NULL,
        [StartedUtc] datetime2 NOT NULL,
        [DeadlineUtc] datetime2 NULL,
        [CompletedUtc] datetime2 NULL,
        [ScorePercentage] decimal(5,2) NULL,
        [Passed] bit NULL,
        [CurrentQuestionIndex] int NOT NULL,
        [QuestionOrderJson] nvarchar(max) NOT NULL,
        [OptionOrderJson] nvarchar(max) NOT NULL,
        [FocusLossCount] int NOT NULL,
        [LastSavedUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_QuizAttempts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_QuizAttempts_JobApplications_JobApplicationId] FOREIGN KEY ([JobApplicationId]) REFERENCES [JobApplications] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_QuizAttempts_Quizzes_QuizId] FOREIGN KEY ([QuizId]) REFERENCES [Quizzes] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [InterviewFeedbacks] (
        [Id] uniqueidentifier NOT NULL,
        [InterviewId] uniqueidentifier NOT NULL,
        [ReviewerId] uniqueidentifier NOT NULL,
        [Rating] int NOT NULL,
        [Comments] nvarchar(4000) NOT NULL,
        [RecommendSelection] bit NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_InterviewFeedbacks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InterviewFeedbacks_AspNetUsers_ReviewerId] FOREIGN KEY ([ReviewerId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InterviewFeedbacks_Interviews_InterviewId] FOREIGN KEY ([InterviewId]) REFERENCES [Interviews] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [ResumeEvaluations] (
        [Id] uniqueidentifier NOT NULL,
        [ResumeId] uniqueidentifier NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [MatchScore] decimal(5,2) NULL,
        [Passed] bit NULL,
        [Summary] nvarchar(max) NULL,
        [MatchedSkillsJson] nvarchar(max) NULL,
        [MissingSkillsJson] nvarchar(max) NULL,
        [ProviderName] nvarchar(100) NULL,
        [EvaluatedUtc] datetime2 NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_ResumeEvaluations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ResumeEvaluations_Resumes_ResumeId] FOREIGN KEY ([ResumeId]) REFERENCES [Resumes] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [VideoReviews] (
        [Id] uniqueidentifier NOT NULL,
        [VideoSubmissionId] uniqueidentifier NOT NULL,
        [ReviewerId] uniqueidentifier NOT NULL,
        [Decision] nvarchar(30) NOT NULL,
        [Comments] nvarchar(2000) NULL,
        [ReviewedUtc] datetime2 NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_VideoReviews] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_VideoReviews_AspNetUsers_ReviewerId] FOREIGN KEY ([ReviewerId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_VideoReviews_VideoSubmissions_VideoSubmissionId] FOREIGN KEY ([VideoSubmissionId]) REFERENCES [VideoSubmissions] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [QuizAnswers] (
        [Id] uniqueidentifier NOT NULL,
        [QuizAttemptId] uniqueidentifier NOT NULL,
        [QuestionId] uniqueidentifier NOT NULL,
        [SelectedOptionIndex] int NOT NULL,
        [SelectedOptionIndicesJson] nvarchar(max) NOT NULL,
        [SavedUtc] datetime2 NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_QuizAnswers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_QuizAnswers_Questions_QuestionId] FOREIGN KEY ([QuestionId]) REFERENCES [Questions] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_QuizAnswers_QuizAttempts_QuizAttemptId] FOREIGN KEY ([QuizAttemptId]) REFERENCES [QuizAttempts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE TABLE [QuizIntegrityEvents] (
        [Id] uniqueidentifier NOT NULL,
        [QuizAttemptId] uniqueidentifier NOT NULL,
        [EventType] nvarchar(50) NOT NULL,
        [OccurredUtc] datetime2 NOT NULL,
        [CreatedUtc] datetime2 NOT NULL,
        [UpdatedUtc] datetime2 NULL,
        CONSTRAINT [PK_QuizIntegrityEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_QuizIntegrityEvents_QuizAttempts_QuizAttemptId] FOREIGN KEY ([QuizAttemptId]) REFERENCES [QuizAttempts] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_ApplicationNotes_AuthorId] ON [ApplicationNotes] ([AuthorId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_ApplicationNotes_JobApplicationId] ON [ApplicationNotes] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_UserId] ON [AuditLogs] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_HiringApprovals_ApproverId] ON [HiringApprovals] ([ApproverId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_HiringApprovals_JobApplicationId] ON [HiringApprovals] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_InterviewFeedbacks_InterviewId] ON [InterviewFeedbacks] ([InterviewId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_InterviewFeedbacks_ReviewerId] ON [InterviewFeedbacks] ([ReviewerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Interviews_JobApplicationId] ON [Interviews] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Interviews_ScheduledById] ON [Interviews] ([ScheduledById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_JobApplications_CandidateId] ON [JobApplications] ([CandidateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_JobApplications_JobOpeningId_CandidateId] ON [JobApplications] ([JobOpeningId], [CandidateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_JobApplications_Status] ON [JobApplications] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_JobOpenings_Status_PublishedUtc] ON [JobOpenings] ([Status], [PublishedUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_LmsAccesses_JobApplicationId] ON [LmsAccesses] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Notifications_UserId_ReadUtc] ON [Notifications] ([UserId], [ReadUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Offers_IssuedById] ON [Offers] ([IssuedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Offers_JobApplicationId] ON [Offers] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Permissions_Code] ON [Permissions] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Questions_QuizId] ON [Questions] ([QuizId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_QuizAnswers_QuestionId] ON [QuizAnswers] ([QuestionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_QuizAnswers_QuizAttemptId_QuestionId] ON [QuizAnswers] ([QuizAttemptId], [QuestionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_QuizAttempts_JobApplicationId_QuizId_CompletedUtc] ON [QuizAttempts] ([JobApplicationId], [QuizId], [CompletedUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_QuizAttempts_QuizId] ON [QuizAttempts] ([QuizId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_QuizIntegrityEvents_QuizAttemptId_OccurredUtc] ON [QuizIntegrityEvents] ([QuizAttemptId], [OccurredUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_Quizzes_JobOpeningId] ON [Quizzes] ([JobOpeningId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ResumeEvaluations_ResumeId] ON [ResumeEvaluations] ([ResumeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Resumes_JobApplicationId] ON [Resumes] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_RolePermissions_PermissionId] ON [RolePermissions] ([PermissionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_StatusHistories_ChangedById] ON [StatusHistories] ([ChangedById]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_StatusHistories_JobApplicationId_ChangedUtc] ON [StatusHistories] ([JobApplicationId], [ChangedUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_TrainingProgresses_TrainingModuleId] ON [TrainingProgresses] ([TrainingModuleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TrainingProgresses_UserId_TrainingModuleId] ON [TrainingProgresses] ([UserId], [TrainingModuleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_VideoReviews_ReviewerId] ON [VideoReviews] ([ReviewerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_VideoReviews_VideoSubmissionId] ON [VideoReviews] ([VideoSubmissionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    CREATE INDEX [IX_VideoSubmissions_JobApplicationId] ON [VideoSubmissions] ([JobApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210203108_QuizAssessmentHardening'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210203108_QuizAssessmentHardening', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [AvailableFromUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [AvailableUntilUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [Description] nvarchar(2000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [Instructions] nvarchar(4000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [MaximumAttempts] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Quizzes] ADD [ShowResultsImmediately] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Questions] ADD [Difficulty] nvarchar(20) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Questions] ADD [IsActive] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    ALTER TABLE [Questions] ADD [IsApproved] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261211145630_QuizArchivingAndApplicationWithdrawal'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261211145630_QuizArchivingAndApplicationWithdrawal', N'10.0.15');
END;

COMMIT;
GO

