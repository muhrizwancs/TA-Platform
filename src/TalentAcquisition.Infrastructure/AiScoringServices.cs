using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

/// <summary>The AI settings that are actually in force (saved settings win over appsettings / environment variables).</summary>
public sealed record EffectiveAiSettings(bool Enabled, bool HasKey, string KeySource, string DefaultSource, AiOptions Options);

/// <summary>
/// Admin-editable AI scoring settings. The API key is encrypted with ASP.NET Core Data Protection before it is stored
/// (keep the key ring on persistent storage: DataProtection:KeysPath) and is never shown again or written to logs.
/// </summary>
public sealed class AiSettingsService(ApplicationDbContext db, IDataProtectionProvider protection, IOptions<AiOptions> config, ClaudeResumeEvaluator claude, ILogger<AiSettingsService> logger) : IAiSettingsService
{
    private const string EnabledKey = "Ai:Enabled", ModelKey = "Ai:Model", ApiKeyKey = "Ai:ApiKey";
    private static readonly Regex ModelPattern = new(@"^[A-Za-z0-9._:\-]{1,100}$", RegexOptions.Compiled);
    private IDataProtector Protector => protection.CreateProtector("TalentAcquisition.AiSettings.v1");

    public async Task<EffectiveAiSettings> GetEffectiveAsync(CancellationToken cancellationToken = default)
    {
        var rows = await db.SystemSettings.AsNoTracking().Where(s => s.Key.StartsWith("Ai:")).ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);
        var cfg = config.Value;
        var configEnabled = cfg.Provider.Equals("Anthropic", StringComparison.OrdinalIgnoreCase);

        var enabled = rows.TryGetValue(EnabledKey, out var savedEnabled) ? bool.TryParse(savedEnabled, out var parsed) && parsed : configEnabled;
        var model = rows.TryGetValue(ModelKey, out var savedModel) && !string.IsNullOrWhiteSpace(savedModel) ? savedModel : cfg.Model;

        var key = cfg.ApiKey;
        var source = string.IsNullOrWhiteSpace(key) ? "None" : "Server configuration";
        if (rows.TryGetValue(ApiKeyKey, out var protectedKey) && !string.IsNullOrWhiteSpace(protectedKey))
        {
            try { key = Protector.Unprotect(protectedKey); source = "Saved in settings"; }
            catch (CryptographicException ex) { logger.LogError(ex, "The saved AI API key cannot be decrypted (data-protection key ring changed?). Enter it again in AI scoring settings."); }
        }
        return new EffectiveAiSettings(enabled, !string.IsNullOrWhiteSpace(key), source, rows.ContainsKey(EnabledKey) ? "Saved in settings" : "Server configuration",
            new AiOptions { Provider = "Anthropic", ApiKey = key, Model = model, BaseUrl = cfg.BaseUrl });
    }

    public async Task<AiSettingsView> GetAsync(CancellationToken cancellationToken = default)
    {
        var e = await GetEffectiveAsync(cancellationToken);
        return new AiSettingsView(e.Enabled, e.Options.Model, e.HasKey, e.KeySource, e.DefaultSource);
    }

    public async Task SaveAsync(AiSettingsUpdate update, CancellationToken cancellationToken = default)
    {
        var model = (update.Model ?? string.Empty).Trim();
        if (!ModelPattern.IsMatch(model)) throw new InvalidOperationException("Enter a valid model name (letters, digits, dots, dashes), for example claude-sonnet-5-5.");
        var newKey = string.IsNullOrWhiteSpace(update.ApiKey) ? null : update.ApiKey.Trim();
        if (newKey is { Length: > 500 } || newKey?.Any(char.IsWhiteSpace) == true) throw new InvalidOperationException("The API key looks invalid (it must be one line, without spaces).");

        var current = await GetEffectiveAsync(cancellationToken);
        var willHaveKey = update.ClearApiKey ? !string.IsNullOrWhiteSpace(config.Value.ApiKey) : newKey is not null || current.HasKey;
        if (update.Enabled && !willHaveKey) throw new InvalidOperationException("Add an API key before switching AI scoring on.");

        await SetAsync(EnabledKey, update.Enabled ? "true" : "false", cancellationToken);
        await SetAsync(ModelKey, model, cancellationToken);
        if (update.ClearApiKey) await SetAsync(ApiKeyKey, null, cancellationToken);
        else if (newKey is not null) await SetAsync(ApiKeyKey, Protector.Protect(newKey), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("AI scoring settings changed (enabled: {Enabled}, model: {Model}, key changed: {KeyChanged}).", update.Enabled, model, newKey is not null || update.ClearApiKey);
    }

    public async Task<AiTestResult> TestAsync(CancellationToken cancellationToken = default)
    {
        var effective = await GetEffectiveAsync(cancellationToken);
        if (!effective.HasKey) return new AiTestResult(false, "No API key is configured yet.", null, 0);

        var sample = new ResumeEvaluationInput(
            "Software Engineer (.NET)", "Build and maintain web applications for our hiring platform.", "Design features, write tests, review code.",
            "Bachelor's degree in computer science or equivalent experience.", "C#, ASP.NET Core, SQL Server, Git, REST APIs",
            "Jane Sample. Software engineer with 5 years of experience building ASP.NET Core web applications in C# with SQL Server and Entity Framework. " +
            "Designed REST APIs, wrote unit tests and used Git and Azure DevOps daily. BSc in Computer Science. Led a team of three developers on a recruitment portal.");
        var timer = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            var result = await claude.EvaluateAsync(sample, effective.Options, timeout.Token);
            return new AiTestResult(true, $"Connected. The AI scored the sample CV {result.Score:0.#}% and found {result.MatchedSkills.Count} matching skill(s). Model: {effective.Options.Model}.", result.Score, timer.ElapsedMilliseconds);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "AI connection test failed with HTTP status {Status}", ex.StatusCode);
            var message = ex.StatusCode switch
            {
                System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden => "The AI provider rejected the API key. Check that it is correct and active.",
                System.Net.HttpStatusCode.NotFound => "The model name was not found. Check the model name.",
                System.Net.HttpStatusCode.TooManyRequests => "The AI provider is rate limiting this key. Try again shortly or check your plan.",
                _ => "The AI provider could not be reached or returned an error. Check network access and the model name."
            };
            return new AiTestResult(false, message, null, timer.ElapsedMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "AI connection test failed");
            return new AiTestResult(false, ex is OperationCanceledException ? "The AI provider did not answer within 45 seconds." : "The AI provider returned an unexpected answer. See the server log for details.", null, timer.ElapsedMilliseconds);
        }
    }

    private async Task SetAsync(string key, string? value, CancellationToken cancellationToken)
    {
        var row = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (value is null) { if (row is not null) db.SystemSettings.Remove(row); return; }
        if (row is null) db.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
        else { row.Value = value; row.UpdatedUtc = DateTime.UtcNow; }
    }
}

/// <summary>In-process queue of applications waiting for CV scoring.</summary>
public sealed class EvaluationQueue : IEvaluationQueue
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>();
    public ChannelReader<Guid> Reader => channel.Reader;
    public void Enqueue(Guid applicationId) => channel.Writer.TryWrite(applicationId);
}

/// <summary>
/// Scores CVs outside the web request, one at a time. Also sweeps for submitted applications that were never scored
/// (for example after a restart), so nothing waits forever. Failures are recorded by the workflow as "manual evaluation needed".
/// </summary>
public sealed class ResumeEvaluationWorker(EvaluationQueue queue, IServiceScopeFactory scopes, ILogger<ResumeEvaluationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                idle.CancelAfter(TimeSpan.FromSeconds(30));
                try
                {
                    var applicationId = await queue.Reader.ReadAsync(idle.Token);
                    await EvaluateAsync(applicationId, stoppingToken);
                    continue;
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { /* nothing queued for 30 s: sweep */ }
                await SweepAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "CV evaluation worker error; continuing.");
                try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }

    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        List<Guid> waiting;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var cutoff = DateTime.UtcNow.AddSeconds(-30);
            waiting = await db.JobApplications.AsNoTracking()
                .Where(a => a.Status == ApplicationStatus.Submitted && a.AppliedUtc < cutoff && a.Resume != null && a.Resume.Evaluation == null)
                .OrderBy(a => a.AppliedUtc).Select(a => a.Id).Take(20).ToListAsync(cancellationToken);
        }
        foreach (var id in waiting) await EvaluateAsync(id, cancellationToken);
    }

    public async Task EvaluateAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var workflow = scope.ServiceProvider.GetRequiredService<IHiringWorkflowService>();
        try { await workflow.EvaluateResumeAsync(applicationId, cancellationToken); }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or DbUpdateConcurrencyException)
        {
            logger.LogInformation("CV evaluation for application {ApplicationId} skipped: {Reason}", applicationId, ex.Message);   // already evaluated, no CV, or handled by another worker
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "CV evaluation failed for application {ApplicationId}", applicationId);
        }
    }
}
