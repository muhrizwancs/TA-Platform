using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Web.Controllers;

public sealed class AiSettingsForm
{
    public bool Enabled { get; set; }
    [Required, StringLength(100), Display(Name = "Model")] public string Model { get; set; } = string.Empty;
    [DataType(DataType.Password), StringLength(500), Display(Name = "API key")] public string? ApiKey { get; set; }
    public bool ClearApiKey { get; set; }
}

public sealed record AiSettingsPage(AiSettingsView Current, AiSettingsForm Form, AiTestResult? Test);

/// <summary>Where administrators switch AI scoring of CVs on/off, store the API key and test the connection.</summary>
[Authorize(Roles = AppRoles.TaOrAdmin)]
public sealed class AiSettingsController(IAiSettingsService settings, ILogger<AiSettingsController> logger, UserManager<ApplicationUser> users) : AppController(users)
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var current = await settings.GetAsync(Ct);
        return View(new AiSettingsPage(current, new AiSettingsForm { Enabled = current.Enabled, Model = current.Model }, null));
    }

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Save(AiSettingsForm form)
    {
        if (!ModelState.IsValid) return View("Index", new AiSettingsPage(await settings.GetAsync(Ct), form, null));
        try
        {
            await settings.SaveAsync(new AiSettingsUpdate(form.Enabled, form.Model, form.ApiKey, form.ClearApiKey), Ct);
            logger.LogInformation("AI scoring settings saved by {User}", User.Identity?.Name);
            Flash(form.Enabled ? "AI scoring is ON. New CVs will be scored by AI (with automatic fallback to the local matcher)." : "AI scoring is OFF. CVs are scored by the built-in local matcher.");
            return RedirectToAction(nameof(Index));
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            return View("Index", new AiSettingsPage(await settings.GetAsync(Ct), form, null));
        }
    }

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Test()
    {
        var current = await settings.GetAsync(Ct);
        var result = await settings.TestAsync(Ct);
        return View("Index", new AiSettingsPage(current, new AiSettingsForm { Enabled = current.Enabled, Model = current.Model }, result));
    }
}
