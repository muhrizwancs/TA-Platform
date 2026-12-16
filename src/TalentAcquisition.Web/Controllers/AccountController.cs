using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TalentAcquisition.Core;
using TalentAcquisition.Web.Models;

namespace TalentAcquisition.Web.Controllers;

public sealed class AccountController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    IAppEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    IConfiguration configuration,
    ILogger<AccountController> logger) : Controller
{
    /// <summary>Account:RequireConfirmedEmail - new candidates must confirm their address before signing in (needs working SMTP).</summary>
    private bool RequireConfirmedEmail => configuration.GetValue<bool>("Account:RequireConfirmedEmail");

    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginRequest { ReturnUrl = returnUrl });

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        if (!ModelState.IsValid) return View(request);
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is not null)
        {
            if (user.IsDeleted)
            {
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
                return View(request);
            }
            if (RequireConfirmedEmail && !user.EmailConfirmed && await userManager.IsInRoleAsync(user, AppRoles.Candidate)
                && await userManager.CheckPasswordAsync(user, request.Password))
            {
                ModelState.AddModelError(string.Empty, "Please confirm your email address first. Use “Resend confirmation email” below if you cannot find the message.");
                return View(request);
            }
            var result = await signInManager.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                if (!string.IsNullOrEmpty(request.ReturnUrl) && Url.IsLocalUrl(request.ReturnUrl)) return LocalRedirect(request.ReturnUrl);
                return await RedirectByRoleAsync(user);
            }
            if (result.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty, "This account is temporarily locked or has been disabled. Try again in a few minutes or contact the administrator.");
                return View(request);
            }
        }
        ModelState.AddModelError(string.Empty, "Invalid email or password.");
        return View(request);
    }

    [HttpGet]
    public IActionResult Register() => View(new RegisterRequest());

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        if (!ModelState.IsValid) return View(request);
        var user = new ApplicationUser { UserName = request.Email, Email = request.Email, DisplayName = request.DisplayName.Trim() };
        var result = await userManager.CreateAsync(user, request.Password);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(user, AppRoles.Candidate);
            if (RequireConfirmedEmail)
            {
                await SendConfirmationEmailAsync(user);
                TempData["Success"] = "Account created. We sent a confirmation link to your email address; open it, then sign in.";
                return RedirectToAction(nameof(Login));
            }
            await signInManager.SignInAsync(user, isPersistent: false);
            TempData["Success"] = "Your account has been created. Browse the open roles and apply.";
            return RedirectToAction("Index", "Jobs");
        }
        foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Description);
        return View(request);
    }

    // ------------------------------------------------------------------ password reset
    [HttpGet]
    public IActionResult ForgotPassword() => View(new ForgotPasswordRequest());

    /// <summary>Always answers the same way so the form cannot be used to discover which emails have accounts.</summary>
    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        if (!ModelState.IsValid) return View(request);
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is not null && !user.IsDeleted)
        {
            try
            {
                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                var link = AbsoluteLink(nameof(ResetPassword), new { email = user.Email, code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)) });
                await emailSender.SendAsync(user.Email!, "Reset your password",
                    $"<p>Hello {System.Net.WebUtility.HtmlEncode(user.DisplayName)},</p><p>We received a request to reset your password. <a href=\"{System.Net.WebUtility.HtmlEncode(link)}\">Choose a new password</a>. The link works once and expires soon.</p><p>If you did not ask for this, ignore this email.</p>");
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Sending the password-reset email failed for user {UserId}", user.Id); }
        }
        TempData["Success"] = "If an account exists for that email address, we have sent password reset instructions.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ResetPassword(string? email, string? code)
        => string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code) ? BadRequest("The reset link is incomplete.") : View(new ResetPasswordRequest { Email = email, Code = code });

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        if (!ModelState.IsValid) return View(request);
        string token;
        try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Code)); }
        catch (FormatException) { ModelState.AddModelError(string.Empty, "This reset link is invalid. Request a new one."); return View(request); }

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null || user.IsDeleted) { TempData["Success"] = "Your password has been reset. You can sign in."; return RedirectToAction(nameof(Login)); }
        var result = await userManager.ResetPasswordAsync(user, token, request.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) ModelState.AddModelError(string.Empty, error.Code == "InvalidToken" ? "This reset link is invalid or has expired. Request a new one." : error.Description);
            return View(request);
        }
        if (!user.EmailConfirmed) { user.EmailConfirmed = true; await userManager.UpdateAsync(user); }   // proves mailbox ownership
        TempData["Success"] = "Your password has been reset. You can sign in.";
        return RedirectToAction(nameof(Login));
    }

    // ------------------------------------------------------------------ email confirmation
    [HttpGet]
    public IActionResult ResendConfirmation() => View(new ForgotPasswordRequest());

    [HttpPost, EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendConfirmation(ForgotPasswordRequest request)
    {
        if (!ModelState.IsValid) return View(request);
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is not null && !user.EmailConfirmed) await SendConfirmationEmailAsync(user);
        TempData["Success"] = "If that address needs confirmation, we have sent a new link.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(string? userId, string? code)
    {
        var user = string.IsNullOrWhiteSpace(userId) ? null : await userManager.FindByIdAsync(userId);
        if (user is null || string.IsNullOrWhiteSpace(code)) return BadRequest("The confirmation link is invalid.");
        try
        {
            var result = await userManager.ConfirmEmailAsync(user, Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code)));
            TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Email confirmed. You can sign in." : "This confirmation link is invalid or has expired.";
        }
        catch (FormatException) { TempData["Error"] = "This confirmation link is invalid."; }
        return RedirectToAction(nameof(Login));
    }

    private async Task SendConfirmationEmailAsync(ApplicationUser user)
    {
        try
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var link = AbsoluteLink(nameof(ConfirmEmail), new { userId = user.Id, code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)) });
            await emailSender.SendAsync(user.Email!, "Confirm your email address",
                $"<p>Hello {System.Net.WebUtility.HtmlEncode(user.DisplayName)},</p><p>Please <a href=\"{System.Net.WebUtility.HtmlEncode(link)}\">confirm your email address</a> to activate your account.</p>");
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Sending the confirmation email failed for user {UserId}", user.Id); }
    }

    /// <summary>Absolute link for emails. Uses Email:PublicBaseUrl when configured so a forged Host header can never poison the link.</summary>
    private string AbsoluteLink(string action, object values)
    {
        var path = Url.Action(action, "Account", values) ?? "/";
        var baseUrl = emailOptions.Value.PublicBaseUrl.TrimEnd('/');
        return string.IsNullOrEmpty(baseUrl) ? $"{Request.Scheme}://{Request.Host}{path}" : baseUrl + path;
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    private async Task<IActionResult> RedirectByRoleAsync(ApplicationUser user)
    {
        var roles = await userManager.GetRolesAsync(user);
        if (roles.Any(r => AppRoles.Staff.Split(',').Contains(r))) return RedirectToAction("Index", "AdminDashboard");
        return RedirectToAction("Index", "CandidateDashboard");
    }
}
