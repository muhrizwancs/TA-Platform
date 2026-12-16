using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TalentAcquisition.Application;
using TalentAcquisition.Core;

namespace TalentAcquisition.Infrastructure;

/// <summary>Real delivery through an SMTP server (Email:Host).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IAppEmailSender
{
    public async Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        var o = options.Value;
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.UseSsl, Timeout = 15000 };
        if (!string.IsNullOrWhiteSpace(o.Username)) client.Credentials = new NetworkCredential(o.Username, o.Password);
        using var message = new MailMessage
        {
            From = new MailAddress(o.FromAddress, o.FromName),
            Subject = subject.Replace("\r", " ").Replace("\n", " "),   // no header injection
            Body = htmlBody,
            IsBodyHtml = true
        };
        message.To.Add(new MailAddress(toAddress));
        await client.SendMailAsync(message, cancellationToken);
    }
}

/// <summary>Fallback when no SMTP server is configured: nothing is sent; the event is logged so the problem is visible.</summary>
public sealed class LogOnlyEmailSender(IOptions<EmailOptions> options, ILogger<LogOnlyEmailSender> logger) : IAppEmailSender
{
    public Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        logger.LogWarning("Email is not configured (Email:Host is empty). Not sent: \"{Subject}\" to {Recipient}.", subject, toAddress);
        if (options.Value.LogBodies) logger.LogInformation("Email body for {Recipient}: {Body}", toAddress, htmlBody);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Emails candidates and employees when an in-app notification is created for them. Staff notifications stay in-app.
/// Runs every 30 seconds, retries failures up to 5 times and never blocks a web request.
/// </summary>
public sealed class NotificationEmailDispatcher(IServiceScopeFactory scopes, IOptions<EmailOptions> options, ILogger<NotificationEmailDispatcher> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private const int MaxAttempts = 5;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            do
            {
                try { await DispatchAsync(stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Notification email dispatch failed; will retry."); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* shutting down */ }
    }

    public async Task DispatchAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IAppEmailSender>();

        var pending = await db.Notifications.Include(n => n.User)
            .Where(n => n.EmailSentUtc == null && n.EmailAttempts < MaxAttempts)
            .OrderBy(n => n.CreatedUtc).Take(BatchSize).ToListAsync(cancellationToken);
        if (pending.Count == 0) return;

        var userIds = pending.Select(n => n.UserId).Distinct().ToList();
        var candidateRoles = new[] { AppRoles.Candidate, AppRoles.Employee };
        var recipients = (await (from ur in db.UserRoles
                                 join r in db.Roles on ur.RoleId equals r.Id
                                 where userIds.Contains(ur.UserId) && candidateRoles.Contains(r.Name!)
                                 select ur.UserId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

        foreach (var notification in pending)
        {
            var email = notification.User?.Email;
            if (!recipients.Contains(notification.UserId) || string.IsNullOrWhiteSpace(email))
            {
                notification.EmailSentUtc = DateTime.UtcNow;   // staff / no address: intentionally not emailed
                continue;
            }
            try
            {
                await sender.SendAsync(email, notification.Title, BuildBody(notification), cancellationToken);
                notification.EmailSentUtc = DateTime.UtcNow;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                notification.EmailAttempts++;
                logger.LogWarning(ex, "Email for notification {NotificationId} failed (attempt {Attempt} of {Max}).", notification.Id, notification.EmailAttempts, MaxAttempts);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private string BuildBody(Notification n)
    {
        static string enc(string value) => System.Net.WebUtility.HtmlEncode(value);
        var baseUrl = options.Value.PublicBaseUrl.TrimEnd('/');
        var link = !string.IsNullOrEmpty(baseUrl) && n.LinkUrl is { Length: > 0 } l && l.StartsWith('/')
            ? $"<p><a href=\"{enc(baseUrl + l)}\">Open in the portal</a></p>" : "";
        return $"<div style=\"font-family:Arial,sans-serif;max-width:560px\"><h2 style=\"color:#0d2c5e\">{enc(n.Title)}</h2><p>{enc(n.Message)}</p>{link}<hr><p style=\"color:#6b778c;font-size:12px\">You receive this email because you have an account on the Talent Acquisition portal.</p></div>";
    }
}
