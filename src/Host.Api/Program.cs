using Hangfire;
using System.Reflection;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Host.Api.Auth;
using Host.Api.Context;
using Host.Api.Middleware;
using Medvya.Identity.Api;
using Medvya.Encounters.Api;
using Medvya.Encounters.Infrastructure;
using Medvya.Prescribing.Api;
using Medvya.Prescribing.Infrastructure;
using Medvya.Notifications.Api;
using Medvya.Notifications.Application;
using Medvya.Notifications.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Medvya.Audit.Api;
using Medvya.Audit.Application;
using Medvya.Billing.Api;
using Medvya.Billing.Infrastructure;
using Medvya.Audit.Infrastructure;
using Medvya.BuildingBlocks.Domain;
using Medvya.BuildingBlocks.Infrastructure;
using Medvya.Identity.Infrastructure;
using Medvya.Patients.Api;
using Medvya.Patients.Infrastructure;
using Medvya.Scheduling.Api;
using Medvya.Scheduling.Application;
using Medvya.Scheduling.Infrastructure;
using Medvya.Leads.Infrastructure;
using Medvya.Tenancy.Api;
using Medvya.Tenancy.Application;
using Medvya.Tenancy.Infrastructure;
using Host.Api.Observability;
using Host.Api.PublicSite;
using Medvya.BuildingBlocks.Security;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddMedvyaTelemetry();
DevClock.AddIfDevelopment(builder); // before the modules: they add the system clock only when none is registered

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    // Files go straight to Blob via scoped SAS, so API bodies stay small; raise per endpoint if one needs more.
    k.Limits.MaxRequestBodySize = 1_048_576;
});

builder.AddMedvyaDataProtection("medvya-api", deployed: builder.Configuration.GetConnectionString("Medvya") is not null); // staff cookies, app tokens and link tokens: the key ring in Blob, wrapped in Key Vault
builder.AddStaffAuthentication();
builder.AddNativeAuthentication(); // the staff app's bearer tokens, on the same server-side sessions (MDV-P5-033)
// Waiting-room TVs sign in with a display token, never a staff session (MDV-P1-031).
builder.Services.AddAuthentication().AddQueueDisplay();
// The patient app's bearer tokens after a right SMS code: their own scheme and policy, never a staff session (MDV-P5-033, ADR-020).
builder.Services.AddAuthentication().AddPatientBearer();
builder.Services.AddAuthorizationBuilder().AddStaffPolicies().AddOperationsPolicies(builder.Configuration).AddStaffAdminPolicy().AddQueueDisplayPolicy().AddPatientPolicy();
// Enums travel as names ("Receptionist"), never as numbers that shift when an enum changes.
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEmailSender(builder.Configuration, () => new Azure.Identity.ManagedIdentityCredential(Azure.Identity.ManagedIdentityId.SystemAssigned));
builder.Services.Configure<InvitationOptions>(builder.Configuration.GetSection("Invitations"));
builder.AddPublicSite();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<RequestContext>();
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<RequestContext>());
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestContext>());
builder.Services.AddScoped<ICurrentFacility>(sp => sp.GetRequiredService<RequestContext>());
builder.Services.AddScoped<ILinkTenant>(sp => sp.GetRequiredService<RequestContext>());
builder.Services.AddScoped<IRequestOrigin>(sp => sp.GetRequiredService<RequestContext>());
// Without a database, audited and flag-gated endpoints cannot resolve IAuditLog / IFeatureFlags and fail closed (500), and no
// capability handler exists, so capability-guarded endpoints answer 403.
if (builder.Configuration.GetConnectionString("Medvya") is { } sql)
{
    builder.Services.AddAuditModule(sql).AddDeniedAccessAudit().AddTenancyModule(sql, builder.Configuration["Storage:ConnectionString"], builder.Configuration["Storage:BlobEndpoint"],
        builder.Configuration.GetSection("Features:InternalOrganisations").Get<Guid[]>()) // Medvya's own test organisations: the Internal release stage (MDV-P5-041)
        .AddIdentityModule(sql).AddPatientsModule(sql).AddSchedulingModule(sql).AddEncountersModule(sql, builder.Configuration, builder.Environment.IsDevelopment()).AddPrescribingModule(sql)
        .AddNotificationsModule(sql, smsSink: builder.Environment.IsDevelopment() && builder.Configuration["Notifications:Sms:Provider"] == "Sink", pushLog: builder.Environment.IsDevelopment())
        .AddScoped<IReminderConsent, PatientReminderConsent>() // after the module: replaces its deny-all default (MDV-P1-019)
        .AddLeadsModule(sql, builder.Configuration.GetSection("Leads:Email").Get<LeadsEmailOptions>() ?? new(),
            new LeadRetentionOptions(builder.Configuration.GetValue("Leads:RetentionMonths", 24))).AddBillingModule(sql).AddCapabilityPolicies();
    DatabaseWarmup.AddTo(builder.Services); // after the modules: it warms the DbContexts they registered (#912)
}
// Ledger digests (MDV-P0-036). Development signs them only when a key is set outside the repository (environment Audit__DigestKey);
// everywhere else a missing key or digest storage is a startup error.
if (builder.Configuration.GetConnectionString("Medvya") is { } ledgerSql && (!builder.Environment.IsDevelopment() || builder.Configuration["Audit:DigestKey"] is { Length: > 0 }))
    builder.Services.AddLedgerDigests(ledgerSql, builder.Configuration, requireStorage: !builder.Environment.IsDevelopment());
var notificationSettings = builder.Configuration.GetSection("Notifications");
builder.Services.Configure<NotificationOptions>(notificationSettings).PostConfigure<NotificationOptions>(o =>
{
    // The binder appends to a list's defaults; a configured list must replace them (dev sets Channels to Email only, #912).
    if (notificationSettings.GetSection("Channels").Get<List<Medvya.Notifications.Domain.NotificationChannel>>() is { Count: > 0 } channels) o.Channels = channels;
    if (notificationSettings.GetSection("BackoffMinutes").Get<List<int>>() is { Count: > 0 } backoff) o.BackoffMinutes = backoff;
});
// Reminder consent comes from the patient's consent receipts. Local runs may switch the check off explicitly; never outside Development.
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue("Notifications:DevAllowAllConsent", false))
    builder.Services.AddSingleton<IReminderConsent, DevAllowAllConsent>();
// The terms gate (MDV-P1-019) may be switched off for local runs only; anywhere else that setting is a startup error, never a silent bypass.
if (!builder.Environment.IsDevelopment() && !builder.Configuration.GetValue("Terms:RequireAcceptance", true))
    throw new InvalidOperationException("Terms:RequireAcceptance=false is allowed in Development only.");
// One deployment serves one country (ADR-003, MDV-P1-002). Unset, onboarding would accept every country: allowed in Development only.
// The build-time OpenAPI export (GetDocument.Insider) runs this file as Production with no settings and serves no requests.
if (Assembly.GetEntryAssembly()?.GetName().Name != "GetDocument.Insider" && builder.Configuration["Onboarding:DeploymentCountry"] is var deploymentCountry
    && (string.IsNullOrEmpty(deploymentCountry) ? !builder.Environment.IsDevelopment() : OnboardingRules.For(deploymentCountry) is null))
    throw new InvalidOperationException("Onboarding:DeploymentCountry must be IN or AE; it may be unset in Development only.");
builder.AddJobs(builder.Configuration.GetConnectionString("Medvya"));
builder.Services.Configure<SchedulingOptions>(builder.Configuration.GetSection("Scheduling"));
// Live board (MDV-P1-029): every hub call runs as the connection's signed-in user, with its session checked again.
builder.Services.AddSchedulingRealtime().AddHubOptions<BoardHub>(o => o.AddFilter<HubRequestContext>());
builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });

builder.Services.AddClientAddress(builder.Configuration); // X-Forwarded-For only from App Service's front end or a listed proxy

var permitsPerMinute = builder.Configuration.GetValue("RateLimiting:PermitsPerMinute", 300);
builder.Services.AddOpenApi(); // document only, exported at build time; no endpoint serves it
builder.Services.AddRateLimiter(o =>
{
    // Across the whole API: per signed-in user, and per client address for requests without a session (GeneralRateLimit, #1365).
    // 300 a minute: the heaviest screen makes about 12 API calls on a first load, so one person stays far below it, and a clinic's
    // staff no longer share one count; the same number per address still covers 15 people signing in within a minute.
    o.AddGeneralLimit(permitsPerMinute);
    // Starting sign-in is cheap to abuse; codes and lockout are enforced by the identity provider.
    o.AddQueueDisplayPairingLimit(builder.Configuration.GetValue("RateLimiting:DisplayPairingPerMinute", 20));
    o.AddPolicy(StaffAuthentication.SignInRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("RateLimiting:SignInPerMinute", 20), Window = TimeSpan.FromMinutes(1) }));
    // Payment webhooks per address: an unknown webhook key reads the payments Key Vault each time, so a scan of made-up keys is cut off here.
    // shortcut: Razorpay delivers every clinic's events from a few shared addresses, so this caps all clinics together; raise it (or partition by key once
    // the key is known) when a busy hour of payments nears it.
    o.AddPolicy(Medvya.Billing.Api.RazorpayEndpoints.WebhookRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("RateLimiting:PaymentWebhooksPerMinute", 120), Window = TimeSpan.FromMinutes(1) }));
});
// Patient search per signed-in user: a desk searches a few times a minute; bulk enumeration is refused. Enforced after sign-in
// (an endpoint filter), because the middleware above runs before authentication and would key every caller as anonymous.
builder.Services.AddUserRateLimit(PatientEndpoints.SearchRateLimit, builder.Configuration.GetValue("RateLimiting:PatientSearchPerMinute", 30));
// The ⌘K lookup runs after a 400 ms typing pause, so a doctor typing steadily makes a few calls a search; per user, after sign-in.
builder.Services.AddUserRateLimit(PatientEndpoints.LookupRateLimit, builder.Configuration.GetValue("RateLimiting:PatientLookupsPerMinute", 60));
// Opening records (and revealing their numbers): a desk opens a few a minute; bulk reading is refused. Per user, after sign-in.
builder.Services.AddUserRateLimit(PatientEndpoints.RecordRateLimit, builder.Configuration.GetValue("RateLimiting:PatientRecordsPerMinute", 30));
// The duplicate check runs (debounced) while the desk types: a few calls per registration. Per user, after sign-in, likewise.
builder.Services.AddUserRateLimit(PatientEndpoints.DuplicateCheckRateLimit, builder.Configuration.GetValue("RateLimiting:DuplicateChecksPerMinute", 60));
// Joining the live board: once per page load and per reconnect; a client looping on it is refused. Per user, after sign-in.
builder.Services.AddUserRateLimit(BoardHub.WatchRateLimit, builder.Configuration.GetValue("RateLimiting:BoardWatchPerMinute", 30));
// Finishing sign-up creates an organisation: once per practice, plus a retry after a slow answer. Per user, after sign-in.
builder.Services.AddUserRateLimit(OnboardingEndpoints.FinishRateLimit, builder.Configuration.GetValue("RateLimiting:OnboardingFinishPerMinute", 5));

builder.Services.AddWebApp();

var app = builder.Build();

app.UseForwardedHeaders(); // first, so every later step sees the client's address
if (!app.Environment.IsDevelopment()) app.UseHsts();
// The Blob origin for signed links: set explicitly (local Azurite), else the managed-identity endpoint's own origin (Azure).
app.UseSecurityHeaders(app.Configuration["Storage:ImageOrigin"] ?? (Uri.TryCreate(app.Configuration["Storage:BlobEndpoint"], UriKind.Absolute, out var blob) ? blob.GetLeftPart(UriPartial.Authority) : null));
app.UseMobileAppVersion(); // a mobile build below MobileApp:MinimumVersion gets 426; requests without the app's header are untouched
app.UseWebApp(); // static files only; reads no session cookie. Before the rate limiter: scripts and the shell page are not counted (#1365)
app.UseRateLimiter();
app.RunPublicSiteBeforeAuthentication(); // public pages never read the session cookie
app.UseStaffAuthentication(); // counts the signed-in requests per user, between authentication and authorization

// Deploy smoke tests (MDV-P0-007) read the version from here: the tag the deploy published with, plus the commit.
var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
app.MapGet("/health", () => Results.Ok(new { status = "ok", version }))
    .AllowAnonymous(); // public: deploy smoke tests
app.MapStaffSession();
app.MapSessionEndpoints(); // right after the session plumbing: keeps the OpenAPI path order
app.MapNativeSignIn();
app.MapSchedulingEndpoints();
app.MapNotifications();
app.UseJobs();
if (app.Services.GetService<RecurringJobRegistration>() is { } retentionJobs) // only with a database, so the Leads module is registered
    retentionJobs.Add(LeadRetentionJob.JobId, m => m.AddOrUpdate<LeadRetentionJob>(LeadRetentionJob.JobId, j => j.RunAsync(CancellationToken.None), Cron.Daily(3)));
if (app.Services.GetService<RecurringJobRegistration>() is { } recurring && app.Services.GetService<Medvya.Audit.Infrastructure.LedgerDigests>() is not null)
{
    recurring.Add(Medvya.Audit.Infrastructure.LedgerJobs.PublishJobId, m => m.AddOrUpdate<Medvya.Audit.Infrastructure.LedgerJobs>(Medvya.Audit.Infrastructure.LedgerJobs.PublishJobId, j => j.PublishAsync(CancellationToken.None), Cron.Daily(1)));
    recurring.Add(Medvya.Audit.Infrastructure.LedgerJobs.VerifyJobId, m => m.AddOrUpdate<Medvya.Audit.Infrastructure.LedgerJobs>(Medvya.Audit.Infrastructure.LedgerJobs.VerifyJobId, j => j.VerifyAsync(CancellationToken.None), Cron.Daily(2)));
}
app.MapPublicSite();
app.MapInvitations();
app.MapPatientSignIn();
app.MapPatientSession();
app.MapOnboarding();
app.MapPracticeSettings();
app.MapDoctors();
app.MapOrganisationRequest();
app.MapOrganisationApproval();
app.MapStaff();
app.MapAccessLog();
app.MapQueueDisplaySession();
app.MapPatientEndpoints();
app.MapAccessRequestEndpoints();
app.MapEncounterEndpoints();
app.MapIntakeEndpoints();
app.MapFormularyEndpoints();
app.MapOrderEndpoints();
app.MapPrescriptionEndpoints();
app.MapReferralEndpoints();
app.MapNoteTemplateEndpoints();
app.MapBillingCatalogue();
app.MapInvoices();
app.MapRazorpay();
app.MapCashSessions();
if (app.Environment.IsDevelopment() && app.Configuration["Authentication:Oidc:Authority"]?.EndsWith(DevIdentityProvider.Path, StringComparison.Ordinal) == true)
    app.MapDevIdentityProvider(Medvya.Identity.Domain.IdentityProviders.Development, async http =>
        await http.RequestServices.GetRequiredService<Medvya.Identity.Infrastructure.Persistence.IdentityDbContext>().Users.AsNoTracking()
            .Where(u => u.Issuer == Medvya.Identity.Domain.IdentityProviders.Development).OrderBy(u => u.DisplayName)
            .Select(u => new DevAccount(u.Subject, u.DisplayName)).ToListAsync(http.RequestAborted));

app.Run();
