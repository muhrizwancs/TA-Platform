namespace TalentAcquisition.Infrastructure;

public sealed class FileStorageOptions
{
    public string RootPath { get; set; } = "App_Data/Uploads";
    public long MaxResumeBytes { get; set; } = 5 * 1024 * 1024;
    public long MaxVideoBytes { get; set; } = 50 * 1024 * 1024;
}

public sealed class DemoSeedOptions
{
    public bool Enabled { get; set; }
    public string Password { get; set; } = string.Empty;
}

/// <summary>The one and only Super Admin. Created at startup if no Super Admin exists yet.</summary>
public sealed class SuperAdminOptions
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string DisplayName { get; set; } = "Super Admin";
}

public sealed class AiOptions
{
    /// <summary>"Local" (built-in keyword/skills matcher, no external calls) or "Anthropic" (Claude API).</summary>
    public string Provider { get; set; } = "Local";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "claude-sonnet-5-5";
    public string BaseUrl { get; set; } = "https://api.anthropic.com";
}

public sealed class EmailOptions
{
    /// <summary>Turns the background dispatcher that emails candidates about status changes on/off. Password-reset mail is sent whenever SMTP is configured.</summary>
    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = "no-reply@localhost";
    public string FromName { get; set; } = "Talent Acquisition";
    /// <summary>Public site address used to build absolute links in emails, e.g. https://careers.example.com (never trusts the Host header).</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;
    /// <summary>Development only: also log the message body when no SMTP server is configured (contains reset links).</summary>
    public bool LogBodies { get; set; }
}
