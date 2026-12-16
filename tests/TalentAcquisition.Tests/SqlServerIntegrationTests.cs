using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Tests;

/// <summary>
/// Runs the riskiest flows against a REAL SQL Server, applying the real migrations to a throw-away database.
/// The in-memory provider cannot catch SQL translation errors, migration mistakes or rowversion behaviour; this does.
/// Enabled only when TA_SQL_TESTS holds a connection string to a server where databases may be created
/// (for example: Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True). Without it the test returns immediately.
/// </summary>
public sealed partial class WorkflowTests
{
    private static string? SqlConnection => Environment.GetEnvironmentVariable("TA_SQL_TESTS");

    private static ApplicationDbContext SqlDb(string connection, string database)
    {
        var builder = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connection) { InitialCatalog = database };
        return new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(builder.ConnectionString).Options);
    }

    [Fact]
    public async Task SqlServer_migrations_and_main_flows_work_on_a_real_database()
    {
        if (string.IsNullOrWhiteSpace(SqlConnection)) return;   // opt-in test (see class comment)

        var database = "ta_it_" + Guid.NewGuid().ToString("N")[..12];
        await using var db = SqlDb(SqlConnection!, database);
        try
        {
            await db.Database.MigrateAsync();   // all migrations, including data repair and back-fill, on an empty database

            // quiz wizard + assignment + publish rules
            var quizzes = new QuizService(db);
            var jobs = new JobService(db);
            var draft = await quizzes.CreateDraftAsync(new QuizDetails("IT quiz", null, null, 0, 50, 1, false, false, true, 3, null, null));
            Assert.Single(await quizzes.GetListAsync(QuizState.Draft, null));
            await quizzes.AddQuestionAsync(draft.Id, new QuizQuestionDraft("Q1", "SingleChoice", ["a", "b"], [0], null, null, "Medium", 1, 0, true, true));
            await quizzes.PublishAsync(draft.Id);
            Assert.Single(await quizzes.GetPublishedAsync());

            var (app, candidate) = await SeedAsync(db, withQuiz: false);
            await jobs.SetQuizAssignmentsAsync(app.JobOpeningId, [draft.Id]);
            var job = await jobs.GetForWorkflowAsync(app.JobOpeningId);
            Assert.Single(job!.Quizzes);

            // candidate flow: translation of the quiz-selection query, grading, status move
            var workflow = NewService(db, GoodCv);
            await workflow.EvaluateResumeAsync(app.Id);
            var take = await workflow.StartQuizAsync(app.Id, candidate.Id);
            Assert.NotNull(take);
            var result = await workflow.SubmitQuizAsync(app.Id, candidate.Id, take!.Questions.ToDictionary(q => q.Id, _ => 0));
            Assert.True(result.Passed);

            // candidate-safe reads and export
            var applications = new ApplicationService(db);
            Assert.NotNull(await applications.GetCandidateApplicationAsync(app.Id, candidate.Id));
            Assert.Null(await applications.GetCandidateApplicationAsync(app.Id, Guid.NewGuid()));
            Assert.Single(await applications.GetForCandidateAsync(candidate.Id));
            Assert.Single((await applications.ExportCandidateDataAsync(candidate.Id)).Applications);

            // soft delete keeps history
            await jobs.SetQuizAssignmentsAsync(app.JobOpeningId, [draft.Id]);
            (await db.JobOpenings.SingleAsync(j => j.Id == app.JobOpeningId)).Status = JobStatus.Closed;
            await db.SaveChangesAsync();
            Assert.True(await quizzes.DeleteAsync(draft.Id));
            Assert.Single(await db.QuizAttempts.ToListAsync());

            // optimistic concurrency: the second of two competing saves is rejected by SQL Server's rowversion
            await using var first = SqlDb(SqlConnection!, database);
            await using var second = SqlDb(SqlConnection!, database);
            var a = await first.JobApplications.SingleAsync();
            var b = await second.JobApplications.SingleAsync();
            a.CoverLetter = "first";
            await first.SaveChangesAsync();
            b.CoverLetter = "second";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
