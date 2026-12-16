using Microsoft.EntityFrameworkCore;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Tests;

public sealed class UserSoftDeletionTests
{
    [Fact]
    public async Task Soft_deleted_user_is_excluded_without_removing_application_history()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApplicationDbContext(options);
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(), UserName = "candidate@example.test", Email = "candidate@example.test", DisplayName = "Candidate"
        };
        var job = new JobOpening { Title = "Engineer", Department = "Engineering", Location = "Remote" };
        var application = new JobApplication { JobOpening = job, Candidate = user };
        db.Users.Add(user);
        db.JobOpenings.Add(job);
        db.JobApplications.Add(application);
        await db.SaveChangesAsync();

        user.IsDeleted = true;
        user.DeletedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();

        Assert.Empty(await db.Users.Where(x => !x.IsDeleted).ToListAsync());
        Assert.NotNull(await db.JobApplications.SingleOrDefaultAsync(x => x.Id == application.Id));
    }
}
