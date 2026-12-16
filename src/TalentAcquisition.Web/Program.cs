using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using TalentAcquisition.Application;
using TalentAcquisition.Core;
using TalentAcquisition.Infrastructure;
using TalentAcquisition.Web.Authorization;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options => options
    .UseSqlServer(connectionString)
    // Log (instead of aborting start-up) if the model snapshot ever drifts from the entities; run `dotnet ef migrations has-pending-model-changes` in CI.
    .ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning)));

builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // Always Secure outside development (the site must be served over HTTPS in production).
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

builder.Services.AddHealthChecks().AddCheck<TalentAcquisition.Web.Filters.DatabaseHealthCheck>("database");

// Brute-force / bot protection for sign-in, sign-up and applying. Per client IP; limits are generous on purpose.
// Behind a reverse proxy set ReverseProxy:Enabled=true so the real client IP (X-Forwarded-For) is used instead of the proxy's.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
if (builder.Configuration.GetValue<bool>("ReverseProxy:Enabled"))
    builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear(); o.KnownProxies.Clear();   // the proxy is the only thing that can reach the app (private network)
    });

builder.Services.Configure<FileStorageOptions>(builder.Configuration.GetSection("FileStorage"));
builder.Services.Configure<WorkflowOptions>(builder.Configuration.GetSection("Workflow"));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection("Ai"));
builder.Services.Configure<SuperAdminOptions>(builder.Configuration.GetSection("SuperAdmin"));
builder.Services.Configure<DemoSeedOptions>(builder.Configuration.GetSection("DemoData"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));

// Email: real SMTP when Email:Host is set, otherwise a logging stand-in so nothing fails silently.
if (!string.IsNullOrWhiteSpace(builder.Configuration["Email:Host"])) builder.Services.AddScoped<IAppEmailSender, SmtpEmailSender>();
else builder.Services.AddScoped<IAppEmailSender, LogOnlyEmailSender>();
if (builder.Configuration.GetValue<bool>("Email:Enabled")) builder.Services.AddHostedService<NotificationEmailDispatcher>();

builder.Services.AddScoped<IJobService, JobService>();
builder.Services.AddScoped<IApplicationService, ApplicationService>();
builder.Services.AddScoped<IHiringWorkflowService, HiringWorkflowService>();
builder.Services.AddScoped<IQuizService, QuizService>();
builder.Services.AddScoped<ITrainingService, TrainingService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<ISecureFileStorage, SecureFileStorage>();
builder.Services.AddSingleton<IResumeTextExtractor, ResumeTextExtractor>();
builder.Services.AddSingleton<IQuizQuestionExtractor, QuizQuestionExtractor>();
builder.Services.AddScoped<KeywordResumeEvaluator>();
builder.Services.AddHttpClient<ClaudeResumeEvaluator>(client => client.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHttpClient<IQuizQuestionAiExtractor, QuizQuestionAiExtractor>(client => client.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddScoped<AiSettingsService>();
builder.Services.AddScoped<IAiSettingsService>(sp => sp.GetRequiredService<AiSettingsService>());
builder.Services.AddScoped<IResumeEvaluator, ResumeEvaluatorSelector>();
builder.Services.AddSingleton<EvaluationQueue>();
builder.Services.AddSingleton<IEvaluationQueue>(sp => sp.GetRequiredService<EvaluationQueue>());
builder.Services.AddHostedService<ResumeEvaluationWorker>();
// The AI API key saved in the admin UI is encrypted with this key ring: keep the folder on persistent storage (DataProtection:KeysPath).
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(keysPath)) keysPath = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Keys");
builder.Services.AddDataProtection().SetApplicationName("TalentAcquisition").PersistKeysToFileSystem(new DirectoryInfo(keysPath));

// Video uploads (up to 50 MB) need a larger request limit than the 30 MB default.
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 60_000_000);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 60_000_000);

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add<TalentAcquisition.Web.Filters.ConcurrencyConflictFilter>();
});
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in AppPermissions.All)
        options.AddPolicy(permission.Code, policy => policy.RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(permission.Code)));
});
builder.Services.AddScoped<IAuthorizationHandler, PermissionHandler>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    // Loud start-up reminders for settings that are fine for development but unsafe in production.
    var startupLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
    if (app.Configuration["AllowedHosts"] is null or "*") startupLog.LogWarning("AllowedHosts is '*'. Set it to your real host name(s).");
    if (app.Configuration.GetValue("Database:AutoInitialize", true)) startupLog.LogWarning("Database:AutoInitialize is on: migrations run at start-up. Prefer running them from the deployment pipeline.");
    if (app.Configuration.GetValue<bool>("DemoData:Enabled")) startupLog.LogWarning("DemoData:Enabled is on. Turn it off in production.");
    if (string.IsNullOrWhiteSpace(app.Configuration["Email:Host"])) startupLog.LogWarning("Email:Host is empty: password-reset and notification emails will NOT be delivered.");
    if (string.IsNullOrWhiteSpace(app.Configuration["DataProtection:KeysPath"])) startupLog.LogWarning("DataProtection:KeysPath is empty: the key ring is stored under the app folder. Point it to persistent storage or saved secrets (AI API key) become unreadable after a redeploy.");
    if (string.IsNullOrWhiteSpace(app.Configuration["Email:PublicBaseUrl"])) startupLog.LogWarning("Email:PublicBaseUrl is empty: email links are built from the request host.");
}

if (app.Configuration.GetValue("Database:AutoInitialize", true))
{
    using var scope = app.Services.CreateScope();
    try
    {
        await DatabaseInitializer.InitializeAsync(scope.ServiceProvider);
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Database initialization failed. Check that SQL Server is running and that ConnectionStrings:DefaultConnection in appsettings.json is correct.");
        throw;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.Use(async (context, next) =>
{
    // Baseline security headers. Camera/microphone stay allowed for this origin because candidates record their video answer in the browser.
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    headers["Permissions-Policy"] = "camera=(self), microphone=(self), geolocation=()";
    // Content-Security-Policy: allow the configured Bootstrap, jQuery, and DataTables CDNs. Inline scripts are still allowed
    // because several pages use small inline scripts; moving them to files (and using nonces) is the next hardening step.
    headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://code.jquery.com https://cdn.datatables.net; style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://cdn.datatables.net; font-src 'self' https://cdn.jsdelivr.net data:; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self' https://cdn.jsdelivr.net https://code.jquery.com https://cdn.datatables.net; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    await next();
});

app.UseStaticFiles();
if (app.Configuration.GetValue<bool>("ReverseProxy:Enabled")) app.UseForwardedHeaders();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

public partial class Program;
