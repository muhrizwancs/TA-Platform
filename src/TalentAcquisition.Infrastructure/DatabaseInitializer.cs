using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

/// <summary>Creates the SQL Server database/tables on first run, then seeds roles, learning modules and (optionally) demo data.</summary>
public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        await PrepareLegacyEnsureCreatedDatabaseAsync(db, cancellationToken);
        await db.Database.MigrateAsync(cancellationToken);
        await EnsureUserAccountSchemaAsync(db, cancellationToken);
        await EnsureQuizSettingsSchemaAsync(db, cancellationToken);
        await EnsureQuestionSchemaAsync(db, cancellationToken);
        await SeedRolesAsync(services);
        await EnsurePermissionSchemaAsync(db, cancellationToken);
        await SeedPermissionsAsync(services, cancellationToken);
        await SeedSuperAdminAsync(services);
        await SeedTrainingModulesAsync(db, cancellationToken);
        await SeedDemoDataAsync(services, cancellationToken);
    }

    private static async Task PrepareLegacyEnsureCreatedDatabaseAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken))
            return;

        var hasMigrationsTable = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'__EFMigrationsHistory'")
            .SingleAsync(cancellationToken) > 0;
        var hasJobTable = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name = N'JobOpenings'")
            .SingleAsync(cancellationToken) > 0;

        if (hasMigrationsTable || !hasJobTable)
            return;

        await db.Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH(N'[Quizzes]', N'IsArchived') IS NULL
                ALTER TABLE [Quizzes] ADD [IsArchived] bit NOT NULL CONSTRAINT [DF_Quizzes_IsArchived] DEFAULT (0);
            IF COL_LENGTH(N'[QuizAttempts]', N'DeadlineUtc') IS NULL
                ALTER TABLE [QuizAttempts] ADD [DeadlineUtc] datetime2 NULL;
            IF COL_LENGTH(N'[QuizAttempts]', N'CurrentQuestionIndex') IS NULL
                ALTER TABLE [QuizAttempts] ADD [CurrentQuestionIndex] int NOT NULL CONSTRAINT [DF_QuizAttempts_CurrentQuestionIndex] DEFAULT (0);
            IF COL_LENGTH(N'[AspNetUsers]', N'IsDeleted') IS NULL
                ALTER TABLE [AspNetUsers] ADD [IsDeleted] bit NOT NULL CONSTRAINT [DF_AspNetUsers_IsDeleted] DEFAULT (0);
            IF COL_LENGTH(N'[AspNetUsers]', N'DeletedUtc') IS NULL
                ALTER TABLE [AspNetUsers] ADD [DeletedUtc] datetime2 NULL;
            """, cancellationToken);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE [__EFMigrationsHistory]
            (
                [MigrationId] nvarchar(150) NOT NULL,
                [ProductVersion] nvarchar(32) NOT NULL,
                CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
            );
            INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES
                (N'20261210203108_QuizAssessmentHardening', N'10.0.15'),
                (N'20261211145630_QuizArchivingAndApplicationWithdrawal', N'10.0.15');
            """, cancellationToken);
    }

    private static async Task EnsureUserAccountSchemaAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'[AspNetUsers]', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'[AspNetUsers]', N'IsDeleted') IS NULL
                    ALTER TABLE [AspNetUsers] ADD [IsDeleted] bit NOT NULL CONSTRAINT [DF_AspNetUsers_IsDeleted] DEFAULT (0);
                IF COL_LENGTH(N'[AspNetUsers]', N'DeletedUtc') IS NULL
                    ALTER TABLE [AspNetUsers] ADD [DeletedUtc] datetime2 NULL;
            END;
            """, cancellationToken);
    }

    private static async Task EnsureQuizSettingsSchemaAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'[Quizzes]', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'[Quizzes]', N'ShuffleQuestions') IS NULL
                    ALTER TABLE [Quizzes] ADD [ShuffleQuestions] bit NOT NULL CONSTRAINT [DF_Quizzes_ShuffleQuestions] DEFAULT (0);

                IF COL_LENGTH(N'[Quizzes]', N'ShuffleOptions') IS NULL
                    ALTER TABLE [Quizzes] ADD [ShuffleOptions] bit NOT NULL CONSTRAINT [DF_Quizzes_ShuffleOptions] DEFAULT (0);

                IF COL_LENGTH(N'[Quizzes]', N'FocusWarningThreshold') IS NULL
                    ALTER TABLE [Quizzes] ADD [FocusWarningThreshold] int NOT NULL CONSTRAINT [DF_Quizzes_FocusWarningThreshold] DEFAULT (3);

                IF COL_LENGTH(N'[Quizzes]', N'Description') IS NULL
                    ALTER TABLE [Quizzes] ADD [Description] nvarchar(2000) NULL;
                IF COL_LENGTH(N'[Quizzes]', N'Instructions') IS NULL
                    ALTER TABLE [Quizzes] ADD [Instructions] nvarchar(4000) NULL;
                IF COL_LENGTH(N'[Quizzes]', N'MaximumAttempts') IS NULL
                    ALTER TABLE [Quizzes] ADD [MaximumAttempts] int NOT NULL CONSTRAINT [DF_Quizzes_MaximumAttempts] DEFAULT (1);
                IF COL_LENGTH(N'[Quizzes]', N'ShowResultsImmediately') IS NULL
                    ALTER TABLE [Quizzes] ADD [ShowResultsImmediately] bit NOT NULL CONSTRAINT [DF_Quizzes_ShowResultsImmediately] DEFAULT (1);
                IF COL_LENGTH(N'[Quizzes]', N'AvailableFromUtc') IS NULL
                    ALTER TABLE [Quizzes] ADD [AvailableFromUtc] datetime2 NULL;
                IF COL_LENGTH(N'[Quizzes]', N'AvailableUntilUtc') IS NULL
                    ALTER TABLE [Quizzes] ADD [AvailableUntilUtc] datetime2 NULL;
            END;
            """, cancellationToken);
    }

    private static async Task EnsureQuestionSchemaAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'[Questions]', N'U') IS NOT NULL
            BEGIN
                IF COL_LENGTH(N'[Questions]', N'QuestionType') IS NULL
                    ALTER TABLE [Questions] ADD [QuestionType] nvarchar(30) NOT NULL CONSTRAINT [DF_Questions_QuestionType] DEFAULT (N'SingleChoice');

                IF COL_LENGTH(N'[Questions]', N'CorrectOptionIndicesJson') IS NULL
                    ALTER TABLE [Questions] ADD [CorrectOptionIndicesJson] nvarchar(500) NOT NULL CONSTRAINT [DF_Questions_CorrectOptionIndicesJson] DEFAULT (N'[]');

                IF COL_LENGTH(N'[Questions]', N'Explanation') IS NULL
                    ALTER TABLE [Questions] ADD [Explanation] nvarchar(2000) NULL;

                IF COL_LENGTH(N'[Questions]', N'Marks') IS NULL
                    ALTER TABLE [Questions] ADD [Marks] decimal(8,2) NOT NULL CONSTRAINT [DF_Questions_Marks] DEFAULT (1);

                IF COL_LENGTH(N'[Questions]', N'Category') IS NULL
                    ALTER TABLE [Questions] ADD [Category] nvarchar(150) NULL;
                IF COL_LENGTH(N'[Questions]', N'Difficulty') IS NULL
                    ALTER TABLE [Questions] ADD [Difficulty] nvarchar(20) NOT NULL CONSTRAINT [DF_Questions_Difficulty] DEFAULT (N'Medium');
                IF COL_LENGTH(N'[Questions]', N'IsActive') IS NULL
                    ALTER TABLE [Questions] ADD [IsActive] bit NOT NULL CONSTRAINT [DF_Questions_IsActive] DEFAULT (1);
                IF COL_LENGTH(N'[Questions]', N'IsApproved') IS NULL
                    ALTER TABLE [Questions] ADD [IsApproved] bit NOT NULL CONSTRAINT [DF_Questions_IsApproved] DEFAULT (1);
            END;
            """, cancellationToken);
    }

    private static async Task EnsurePermissionSchemaAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'[Permissions]', N'U') IS NULL
            BEGIN
                CREATE TABLE [Permissions] ([Id] uniqueidentifier NOT NULL CONSTRAINT [PK_Permissions] PRIMARY KEY, [Code] nvarchar(100) NOT NULL, [Name] nvarchar(200) NOT NULL, [Category] nvarchar(100) NOT NULL, [Description] nvarchar(500) NULL);
                CREATE UNIQUE INDEX [IX_Permissions_Code] ON [Permissions] ([Code]);
            END;
            IF OBJECT_ID(N'[RolePermissions]', N'U') IS NULL
            BEGIN
                CREATE TABLE [RolePermissions] ([RoleId] uniqueidentifier NOT NULL, [PermissionId] uniqueidentifier NOT NULL, [GrantedUtc] datetime2 NOT NULL, CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleId], [PermissionId]), CONSTRAINT [FK_RolePermissions_Permissions_PermissionId] FOREIGN KEY ([PermissionId]) REFERENCES [Permissions] ([Id]) ON DELETE CASCADE, CONSTRAINT [FK_RolePermissions_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE);
                CREATE INDEX [IX_RolePermissions_PermissionId] ON [RolePermissions] ([PermissionId]);
            END;
            IF OBJECT_ID(N'[RoleMetadata]', N'U') IS NULL
            BEGIN
                CREATE TABLE [RoleMetadata] ([RoleId] uniqueidentifier NOT NULL CONSTRAINT [PK_RoleMetadata] PRIMARY KEY, [Description] nvarchar(1000) NULL, [IsActive] bit NOT NULL CONSTRAINT [DF_RoleMetadata_IsActive] DEFAULT 1, CONSTRAINT [FK_RoleMetadata_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE);
            END;
            """, cancellationToken);
    }

    private static async Task SeedPermissionsAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        foreach (var definition in AppPermissions.All)
        {
            var permission = await db.Permissions.SingleOrDefaultAsync(x => x.Code == definition.Code, cancellationToken);
            if (permission is null)
                db.Permissions.Add(permission = new Permission { Code = definition.Code, Name = definition.Name, Category = definition.Category, Description = definition.Description });
            else
            {
                permission.Name = definition.Name;
                permission.Category = definition.Category;
                permission.Description = definition.Description;
            }
        }
        await db.SaveChangesAsync(cancellationToken);

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var (roleName, codes) in AppPermissions.RoleDefaults)
        {
            var role = await roleManager.FindByNameAsync(roleName);
            if (role is null) continue;
            var permissions = await db.Permissions.Where(x => codes.Contains(x.Code)).ToListAsync(cancellationToken);
            var existing = await db.RolePermissions.Where(x => x.RoleId == role.Id).Select(x => x.PermissionId).ToListAsync(cancellationToken);
            db.RolePermissions.AddRange(permissions.Where(x => !existing.Contains(x.Id)).Select(x => new RolePermission { RoleId = role.Id, PermissionId = x.Id }));
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public static async Task SeedRolesAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in AppRoles.All)
        {
            if (await roleManager.RoleExistsAsync(role)) continue;
            var result = await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            if (!result.Succeeded) throw new InvalidOperationException($"Unable to create role '{role}': {string.Join(", ", result.Errors.Select(e => e.Description))}");
        }
    }

    /// <summary>Makes sure exactly one Super Admin exists. Further staff (HR, TA, ...) are created by that Super Admin in the UI.</summary>
    public static async Task SeedSuperAdminAsync(IServiceProvider services)
    {
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var options = services.GetRequiredService<IOptions<SuperAdminOptions>>().Value;

        if ((await userManager.GetUsersInRoleAsync(AppRoles.SuperAdmin)).Count > 0) return;
        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
            throw new InvalidOperationException("No Super Admin exists yet. Set SuperAdmin:Email and SuperAdmin:Password (appsettings.json, user secrets or the SuperAdmin__Password environment variable).");

        var user = await userManager.FindByEmailAsync(options.Email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = options.Email, Email = options.Email, EmailConfirmed = true, DisplayName = options.DisplayName };
            var result = await userManager.CreateAsync(user, options.Password);
            if (!result.Succeeded) throw new InvalidOperationException("Unable to create the Super Admin: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
        await userManager.AddToRoleAsync(user, AppRoles.SuperAdmin);
    }

    private static async Task SeedTrainingModulesAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        if (await db.TrainingModules.AnyAsync(cancellationToken)) return;
        db.TrainingModules.AddRange(
            new TrainingModule { SortOrder = 1, Category = "Onboarding", Title = "Welcome & Company Orientation", DurationMinutes = 10, Description = "Who we are, how we work and what to expect in your first weeks.",
                Body = "Welcome to the team! This module introduces our mission, values and the way our departments work together.\n\nIn your first week you will meet your manager, receive your equipment and be assigned an onboarding buddy.\n\nKeep this portal bookmarked: it is where your trainings, quizzes and future development plans live." },
            new TrainingModule { SortOrder = 2, Category = "Compliance", Title = "Code of Conduct & Ethics", DurationMinutes = 15, Description = "Our expectations for professional, respectful and ethical behaviour.",
                Body = "We treat colleagues, customers and partners with respect. Harassment and discrimination of any kind are not tolerated.\n\nDeclare conflicts of interest early. Never accept gifts that could influence a business decision.\n\nIf you see something wrong, report it to your manager or HR. Good-faith reports are protected." },
            new TrainingModule { SortOrder = 3, Category = "Security", Title = "Information Security Basics", DurationMinutes = 15, Description = "Protect company and customer data from day one.",
                Body = "Use a unique, long password for every account and enable multi-factor authentication wherever it is offered.\n\nBe careful with links and attachments in unexpected emails. When in doubt, ask IT before clicking.\n\nNever store customer data on personal devices or share it through personal accounts." },
            new TrainingModule { SortOrder = 4, Category = "Role training", Title = "Tools & Systems Walkthrough", DurationMinutes = 20, Description = "The systems you will use every day.",
                Body = "Your manager will grant you access to the tools for your role. This module lists the main systems: email and calendar, chat, ticketing and the HR self-service portal.\n\nTake notes on questions as you explore and bring them to your first one-to-one." },
            new TrainingModule { SortOrder = 5, Category = "Development", Title = "Continuous Learning at Work", DurationMinutes = 10, Description = "How to plan and track your growth after onboarding.",
                Body = "Agree on two or three learning goals with your manager every quarter.\n\nNew courses are added to this portal regularly. Completing them is part of your development plan and is visible to your manager." });
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedDemoDataAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<DemoSeedOptions>>().Value;
        if (!options.Enabled) return;
        if (string.IsNullOrWhiteSpace(options.Password)) throw new InvalidOperationException("DemoData:Password must be set when DemoData:Enabled is true.");

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var db = services.GetRequiredService<ApplicationDbContext>();

        foreach (var role in new[] { AppRoles.HrDepartment, AppRoles.TalentAcquisition, AppRoles.Management, AppRoles.HiringDepartment, AppRoles.Candidate })
        {
            var email = $"demo.{role.ToLowerInvariant()}@talentacquisition.local";
            var user = await userManager.FindByEmailAsync(email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    UserName = email, Email = email, EmailConfirmed = true, DisplayName = $"Demo {role}",
                    Department = role == AppRoles.HiringDepartment ? "Engineering" : null
                };
                var result = await userManager.CreateAsync(user, options.Password);
                if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            }
            if (!await userManager.IsInRoleAsync(user, role)) await userManager.AddToRoleAsync(user, role);
        }

        if (await db.JobOpenings.AnyAsync(cancellationToken)) return;

        var dotnet = new JobOpening
        {
            Title = "Senior .NET Engineer", Department = "Engineering", Location = "Hybrid - Islamabad", EmploymentType = "Full-time", VacancyCount = 2,
            Description = "Build secure, scalable recruitment products with modern .NET and SQL Server.",
            Responsibilities = "Design APIs, review code, write unit tests and mentor engineers.",
            EligibilityCriteria = "5+ years of software engineering experience with C# and web APIs.",
            RequiredSkills = "C#, ASP.NET Core, SQL Server, Entity Framework, REST APIs, Git",
            MinMatchScore = 50, Status = JobStatus.Published, PublishedUtc = DateTime.UtcNow, ClosingUtc = DateTime.UtcNow.AddDays(60),
            VideoPrompt = "In 30-60 seconds, introduce yourself and describe the most challenging system you have built."
        };
        var recruiter = new JobOpening
        {
            Title = "Talent Acquisition Specialist", Department = "People Operations", Location = "Remote", EmploymentType = "Full-time", VacancyCount = 1,
            Description = "Lead candidate engagement and recruitment operations.",
            Responsibilities = "Source candidates, coordinate interviews and manage stakeholder communication.",
            EligibilityCriteria = "3+ years in talent acquisition or recruitment.",
            RequiredSkills = "Recruiting, Sourcing, Stakeholder management, Interviewing, Applicant tracking",
            MinMatchScore = 50, Status = JobStatus.Published, PublishedUtc = DateTime.UtcNow, ClosingUtc = DateTime.UtcNow.AddDays(60)
        };
        var draft = new JobOpening
        {
            Title = "Product Design Intern", Department = "Product", Location = "Lahore", EmploymentType = "Internship", VacancyCount = 1,
            Description = "Support user research and product design initiatives.", Responsibilities = "Create prototypes and contribute to the design system.",
            EligibilityCriteria = "Portfolio and current design studies.", RequiredSkills = "Figma, UX research, Prototyping", Status = JobStatus.Draft, ClosingUtc = DateTime.UtcNow.AddDays(60)
        };
        db.JobOpenings.AddRange(dotnet, recruiter, draft);

        AddQuiz(db, dotnet, "Senior .NET Engineer screening quiz", 60, 15,
            ("Which keyword makes an EF Core query read-only and faster when entities will not be modified?", new[] { "AsNoTracking()", "AsReadOnly()", "IgnoreChanges()", "NoTrack()" }, 0),
            ("In ASP.NET Core, which interface is used to register services in the dependency injection container?", new[] { "IServiceCollection", "IHostBuilder", "IApplicationBuilder", "IConfiguration" }, 0),
            ("What does the 'async' keyword alone do to a method?", new[] { "Makes it run on a new thread", "Allows the use of await inside it", "Makes it faster", "Makes it thread-safe" }, 1),
            ("Which SQL clause filters rows after GROUP BY aggregation?", new[] { "WHERE", "HAVING", "ORDER BY", "DISTINCT" }, 1),
            ("Which HTTP status code means a resource was created?", new[] { "200", "201", "204", "302" }, 1));

        AddQuiz(db, recruiter, "Talent Acquisition screening quiz", 60, 10,
            ("What does 'time-to-hire' measure?", new[] { "Days from job posting to offer acceptance", "Days between two interviews", "Length of an interview", "Days a job stays advertised" }, 0),
            ("Which is the best practice for structured interviews?", new[] { "Ask each candidate different questions", "Use the same scored questions for all candidates", "Skip scoring to save time", "Decide before the interview" }, 1),
            ("A passive candidate is someone who...", new[] { "Rejected your offer", "Is not actively looking but may be open to opportunities", "Never replies", "Applied twice" }, 1),
            ("Which source is usually best for specialised senior roles?", new[] { "Mass job boards only", "Targeted sourcing and referrals", "Walk-ins", "Newspaper ads" }, 1));

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddQuiz(ApplicationDbContext db, JobOpening job, string title, decimal passing, int minutes,
        params (string Text, string[] Options, int Correct)[] questions)
    {
        var quiz = new Quiz { JobOpening = job, Title = title, PassingPercentage = passing, TimeLimitMinutes = minutes, IsActive = true };
        var order = 1;
        foreach (var q in questions)
            quiz.Questions.Add(new Question { Text = q.Text, OptionsJson = JsonSerializer.Serialize(q.Options), CorrectOptionIndex = q.Correct, CorrectOptionIndicesJson = JsonSerializer.Serialize(new[] { q.Correct }), SortOrder = order++ });
        quiz.JobAssignments.Add(new JobQuizAssignment { JobOpening = job, SortOrder = 1 });
        db.Quizzes.Add(quiz);
    }
}
