using System.Net;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Infrastructure;

namespace TalentAcquisition.Tests;

public sealed partial class WorkflowTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    private const string ClaudeAnswer = "{\"content\":[{\"type\":\"text\",\"text\":\"{\\\"score\\\":82,\\\"matched\\\":[\\\"C#\\\"],\\\"missing\\\":[\\\"Azure\\\"],\\\"summary\\\":\\\"Strong match.\\\"}\"}]}";

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static (AiSettingsService settings, ApplicationDbContext db, StubHandler handler, ClaudeResumeEvaluator claude) NewAi(Func<HttpRequestMessage, HttpResponseMessage>? respond = null, AiOptions? config = null)
    {
        var db = NewDb();
        var handler = new StubHandler(respond ?? (_ => Json(ClaudeAnswer)));
        var claude = new ClaudeResumeEvaluator(new HttpClient(handler));
        var settings = new AiSettingsService(db, DataProtectionProvider.Create("ta-tests"), Options.Create(config ?? new AiOptions()), claude, NullLogger<AiSettingsService>.Instance);
        return (settings, db, handler, claude);
    }

    private static ResumeEvaluationInput Cv(bool? useAi = null) =>
        new("Engineer", "Build web apps", "Code", "Degree", "C#, SQL", "Five years of C# and SQL development on ASP.NET Core web applications with Git and unit testing experience.", useAi);

    [Fact]
    public async Task Ai_settings_store_the_key_encrypted_and_require_a_key_before_enabling()
    {
        var (settings, db, _, _) = NewAi();

        await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveAsync(new AiSettingsUpdate(true, "claude-sonnet-5-5", null, false)));   // no key yet
        await settings.SaveAsync(new AiSettingsUpdate(true, "claude-sonnet-5-5", "sk-test-secret-123", false));

        var view = await settings.GetAsync();
        Assert.True(view.Enabled);
        Assert.True(view.HasApiKey);
        Assert.Equal("Saved in settings", view.KeySource);
        var stored = (await db.SystemSettings.SingleAsync(s => s.Key == "Ai:ApiKey")).Value;
        Assert.DoesNotContain("sk-test-secret-123", stored);   // encrypted at rest
        Assert.Equal("sk-test-secret-123", (await settings.GetEffectiveAsync()).Options.ApiKey);

        await settings.SaveAsync(new AiSettingsUpdate(false, "claude-sonnet-5-5", null, true));   // switch off and remove the key
        Assert.False((await settings.GetAsync()).HasApiKey);
        await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveAsync(new AiSettingsUpdate(false, "bad model name!", null, false)));
    }

    [Fact]
    public async Task Selector_uses_AI_only_when_switched_on_and_falls_back_safely()
    {
        var (settings, _, handler, claude) = NewAi();
        var selector = new ResumeEvaluatorSelector(new KeywordResumeEvaluator(), claude, settings, NullLogger<ResumeEvaluatorSelector>.Instance);

        Assert.Equal("Local skills matcher", (await selector.EvaluateAsync(Cv())).Provider);          // default: off
        Assert.Equal(0, handler.Calls);
        Assert.Contains("AI not configured", (await selector.EvaluateAsync(Cv(useAi: true))).Provider);   // job asks for AI, no key

        await settings.SaveAsync(new AiSettingsUpdate(true, "claude-sonnet-5-5", "sk-test", false));
        var ai = await selector.EvaluateAsync(Cv());
        Assert.StartsWith("Claude", ai.Provider);
        Assert.Equal(82m, ai.Score);
        Assert.Equal("Local skills matcher", (await selector.EvaluateAsync(Cv(useAi: false))).Provider);   // per-job override wins
    }

    [Fact]
    public async Task Selector_falls_back_to_the_local_matcher_when_the_AI_provider_fails()
    {
        var (settings, _, handler, claude) = NewAi(_ => Json("{}", HttpStatusCode.InternalServerError));
        await settings.SaveAsync(new AiSettingsUpdate(true, "claude-sonnet-5-5", "sk-test", false));
        var selector = new ResumeEvaluatorSelector(new KeywordResumeEvaluator(), claude, settings, NullLogger<ResumeEvaluatorSelector>.Instance);

        var result = await selector.EvaluateAsync(Cv());

        Assert.Contains("AI fallback", result.Provider);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Connection_test_reports_success_and_explains_a_rejected_key_without_leaking_it()
    {
        var (ok, _, _, _) = NewAi();
        await ok.SaveAsync(new AiSettingsUpdate(false, "claude-sonnet-5-5", "sk-test-secret-123", false));
        var good = await ok.TestAsync();
        Assert.True(good.Success);
        Assert.Equal(82m, good.Score);

        var (bad, _, _, _) = NewAi(_ => Json("{}", HttpStatusCode.Unauthorized));
        await bad.SaveAsync(new AiSettingsUpdate(false, "claude-sonnet-5-5", "sk-test-secret-123", false));
        var rejected = await bad.TestAsync();
        Assert.False(rejected.Success);
        Assert.Contains("rejected the API key", rejected.Message);
        Assert.DoesNotContain("sk-test-secret-123", rejected.Message);

        var (none, _, _, _) = NewAi();
        Assert.False((await none.TestAsync()).Success);   // no key at all
    }
}
