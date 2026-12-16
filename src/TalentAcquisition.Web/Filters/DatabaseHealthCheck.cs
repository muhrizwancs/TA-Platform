using Microsoft.Extensions.Diagnostics.HealthChecks;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Web.Filters;

/// <summary>/health reports unhealthy when the database cannot be reached, so load balancers and monitors notice.</summary>
public sealed class DatabaseHealthCheck(ApplicationDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try { return await db.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy("Database reachable") : HealthCheckResult.Unhealthy("Database not reachable"); }
        catch (Exception ex) { return HealthCheckResult.Unhealthy("Database check failed", ex); }
    }
}
