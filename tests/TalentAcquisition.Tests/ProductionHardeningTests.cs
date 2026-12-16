using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Tests;

public sealed partial class WorkflowTests
{
    private sealed class RecordingSender : IAppEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = [];
        public bool Fail { get; set; }
        public Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            if (Fail) throw new InvalidOperationException("smtp down");
            Sent.Add((toAddress, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private static (NotificationEmailDispatcher dispatcher, IServiceScopeFactory scopes, RecordingSender sender, string dbName) NewDispatcher()
    {
        var dbName = Guid.NewGuid().ToString();
        var sender = new RecordingSender();
        var services = new ServiceCollection();
        services.AddDbContext<ApplicationDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton<IAppEmailSender>(sender);
        var provider = services.BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var options = Options.Create(new EmailOptions { Enabled = true, PublicBaseUrl = "https://careers.example.com" });
        return (new NotificationEmailDispatcher(scopes, options, NullLogger<NotificationEmailDispatcher>.Instance), scopes, sender, dbName);
    }

    [Fact]
    public async Task Email_dispatcher_mails_candidates_once_skips_staff_and_escapes_content()
    {
        var (dispatcher, scopes, sender, _) = NewDispatcher();
        Guid candidateId = Guid.NewGuid(), staffId = Guid.NewGuid();
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var candidateRole = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.Candidate, NormalizedName = AppRoles.Candidate.ToUpperInvariant() };
            var staffRole = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.TalentAcquisition, NormalizedName = AppRoles.TalentAcquisition.ToUpperInvariant() };
            db.Roles.AddRange(candidateRole, staffRole);
            db.Users.AddRange(
                new ApplicationUser { Id = candidateId, UserName = "c@test.local", Email = "c@test.local", DisplayName = "Cand" },
                new ApplicationUser { Id = staffId, UserName = "s@test.local", Email = "s@test.local", DisplayName = "Staff" });
            db.UserRoles.AddRange(new IdentityUserRole<Guid> { UserId = candidateId, RoleId = candidateRole.Id }, new IdentityUserRole<Guid> { UserId = staffId, RoleId = staffRole.Id });
            db.Notifications.AddRange(
                new Notification { UserId = candidateId, Title = "Application update <b>", Message = "You passed & moved on", LinkUrl = "/Applications/Track/1" },
                new Notification { UserId = staffId, Title = "New application", Message = "Please review" });
            await db.SaveChangesAsync();
        }

        await dispatcher.DispatchAsync(CancellationToken.None);
        await dispatcher.DispatchAsync(CancellationToken.None);   // second run must not resend

        var mail = Assert.Single(sender.Sent);
        Assert.Equal("c@test.local", mail.To);
        Assert.Contains("&lt;b&gt;", mail.Body);                              // HTML-encoded
        Assert.Contains("https://careers.example.com/Applications/Track/1", mail.Body);
        using var verify = scopes.CreateScope();
        var check = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.All(await check.Notifications.ToListAsync(), n => Assert.NotNull(n.EmailSentUtc));   // staff one marked handled, never mailed
    }

    [Fact]
    public async Task Email_dispatcher_retries_failures_up_to_the_limit()
    {
        var (dispatcher, scopes, sender, _) = NewDispatcher();
        sender.Fail = true;
        var candidateId = Guid.NewGuid();
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var role = new IdentityRole<Guid> { Id = Guid.NewGuid(), Name = AppRoles.Candidate, NormalizedName = "CANDIDATE" };
            db.Roles.Add(role);
            db.Users.Add(new ApplicationUser { Id = candidateId, UserName = "c@test.local", Email = "c@test.local", DisplayName = "Cand" });
            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = candidateId, RoleId = role.Id });
            db.Notifications.Add(new Notification { UserId = candidateId, Title = "T", Message = "M" });
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < 7; i++) await dispatcher.DispatchAsync(CancellationToken.None);

        using var verify = scopes.CreateScope();
        var n = await verify.ServiceProvider.GetRequiredService<ApplicationDbContext>().Notifications.SingleAsync();
        Assert.Null(n.EmailSentUtc);
        Assert.Equal(5, n.EmailAttempts);   // gave up after 5 tries
        sender.Fail = false;
        await dispatcher.DispatchAsync(CancellationToken.None);
        Assert.Empty(sender.Sent);          // exhausted notifications are not retried forever
    }

    [Fact]
    public async Task Submitting_an_application_stores_the_privacy_consent_time()
    {
        await using var db = NewDb();
        var candidate = new ApplicationUser { Id = Guid.NewGuid(), UserName = "c@test.local", Email = "c@test.local", DisplayName = "Cand" };
        var job = NewJob("Consent job");
        job.Status = JobStatus.Published;
        db.Users.Add(candidate);
        db.JobOpenings.Add(job);
        await db.SaveChangesAsync();
        var consentTime = new DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Utc);

        var application = await new ApplicationService(db).SubmitAsync(candidate.Id, job.Id, null, null, new StoredFile("cv.pdf", "resumes/x.pdf", "application/pdf", 10), CancellationToken.None, consentTime);

        Assert.Equal(consentTime, (await db.JobApplications.SingleAsync(a => a.Id == application.Id)).ConsentGivenUtc);
    }

    [Fact]
    public async Task Candidate_data_export_contains_own_data_only_and_no_internal_notes()
    {
        await using var db = NewDb();
        var (app, candidate) = await SeedAsync(db, withQuiz: false);
        var other = new ApplicationUser { Id = Guid.NewGuid(), UserName = "o@test.local", Email = "o@test.local", DisplayName = "Other" };
        db.Users.Add(other);
        db.JobApplications.Add(new JobApplication { JobOpeningId = app.JobOpeningId, CandidateId = other.Id });
        db.ApplicationNotes.Add(new ApplicationNote { JobApplicationId = app.Id, AuthorId = candidate.Id, Body = "INTERNAL: weak communication" });
        await db.SaveChangesAsync();

        var export = await new ApplicationService(db).ExportCandidateDataAsync(candidate.Id);

        Assert.Equal("c@test.local", export.Email);
        var exported = Assert.Single(export.Applications);
        Assert.Equal(".NET Engineer", exported.JobTitle);
        Assert.Equal("cv.pdf", exported.CvFileName);
        Assert.DoesNotContain("INTERNAL", System.Text.Json.JsonSerializer.Serialize(export));
    }
}
