using System.Text.Json.Serialization;
using FariyadSetu.Api.Configuration;
using FariyadSetu.Api.Data;
using FariyadSetu.Api.Jobs;
using FariyadSetu.Api.Services;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- configuration
// Secrets live in infra/.env, never in appsettings.json (CLAUDE.md section 9).
builder.Configuration.AddRepoDotEnv(builder.Environment.ContentRootPath);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "No database connection. Copy infra/.env.example to infra/.env, run infra\\gen-secrets.ps1 " +
        "and infra\\db-setup.ps1, then start the API again.");

var demoMode = builder.Configuration["DEMO_MODE"]?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;
var jwtSecret = builder.Configuration["JWT_SECRET"] ?? "";
var encryptionKey = builder.Configuration["ENCRYPTION_KEY"] ?? "";

// ---------------------------------------------------------------- logging
builder.Host.UseSerilog((context, services, config) => config
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}"));

// ---------------------------------------------------------------- services
builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(connectionString);
    if (builder.Environment.IsDevelopment())
    {
        options.EnableDetailedErrors();
    }
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IFieldProtector>(_ => new FieldProtector(encryptionKey));
builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
builder.Services.AddScoped<IOfficerAccountService, OfficerAccountService>();
builder.Services.AddScoped<IPublicStatsService, PublicStatsService>();
builder.Services.AddScoped<IAuditLog, AuditLog>();
builder.Services.AddSingleton<IJwtTokenService>(_ => new JwtTokenService(jwtSecret));

// The in-process event bus that stands in for Redis. Singleton: one bus for the whole API.
builder.Services.AddSingleton<ITicketEventBus, TicketEventBus>();
builder.Services.AddHostedService<TicketEventLogService>();

// Live queue updates (CLAUDE.md section 8). A second subscriber on the same bus.
builder.Services.AddSignalR();
builder.Services.AddHostedService<TicketHubBroadcaster>();

builder.Services.AddScoped<ITicketNumberGenerator, TicketNumberGenerator>();
builder.Services.AddScoped<IWorkingDayCalculator, WorkingDayCalculator>();
builder.Services.AddScoped<ISlaClock, SlaClock>();
builder.Services.AddScoped<IEscalationService, EscalationService>();
builder.Services.AddScoped<IDemoService, DemoService>();
builder.Services.AddScoped<IAttachmentService, AttachmentService>();
builder.Services.AddScoped<ITicketDetailLoader, TicketDetailLoader>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<DashboardRefreshJob>();
builder.Services.AddScoped<SampleTicketSeeder>();
builder.Services.AddScoped<EscalationJob>();
builder.Services.AddScoped<PendencyDigestJob>();
builder.Services.AddScoped<IRoutingEngine, RoutingEngine>();
builder.Services.AddScoped<IJurisdictionScope, JurisdictionScope>();
builder.Services.AddScoped<ITicketService, TicketService>();

// Citizen app (Step 7): OTP sign-in, and the bot's chat bubbles written off the event bus.
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IOtpService, OtpService>();
builder.Services.AddSingleton<IMessageTemplates>(sp =>
    MessageTemplates.FromDataDir(sp.GetRequiredService<IConfiguration>()["DataDir"]
        ?? throw new InvalidOperationException("DataDir is not configured - is infra/.env present?")));
builder.Services.AddScoped<ICitizenChatWriter, CitizenChatWriter>();
builder.Services.AddHostedService<CitizenChatService>();

// Notifications (Step 8): Web Push + SMS, delivered and retried by Hangfire.
builder.Services.AddSingleton<IPushSender, WebPushSender>();
var smsProvider = (builder.Configuration["SMS_PROVIDER"] ?? "log").Trim().ToLowerInvariant();
if (smsProvider == AndroidGatewaySmsProvider.ProviderName && !string.IsNullOrWhiteSpace(builder.Configuration["SMS_GATEWAY_URL"]))
{
    builder.Services.AddHttpClient<AndroidGatewaySmsProvider>();
    builder.Services.AddSingleton<ISmsProvider>(sp => sp.GetRequiredService<AndroidGatewaySmsProvider>());
}
else
{
    if (smsProvider != LogSmsProvider.ProviderName)
    {
        Log.Warning("SMS_PROVIDER={Provider} needs SMS_GATEWAY_URL; using the log provider instead", smsProvider);
    }
    builder.Services.AddSingleton<ISmsProvider, LogSmsProvider>();
}
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<INotificationQueue, HangfireNotificationQueue>();
builder.Services.AddScoped<NotificationDeliveryJob>();
builder.Services.AddScoped<DataSeeder>();

// The Python AI service (CLAUDE.md section 6). Internal only, on AI_URL. Every caller has a
// fallback, so a stopped AI service degrades the demo - it never breaks it.
builder.Services.AddHttpClient<IAiClient, AiClient>(client =>
{
    // 127.0.0.1, not localhost: see the AI_URL note in infra/.env.example (a 2-second IPv6 stall).
    client.BaseAddress = new Uri(builder.Configuration["AI_URL"] ?? "http://127.0.0.1:8000");
    // Long enough for an LLM call plus one retry; short enough that a citizen is not left waiting.
    client.Timeout = TimeSpan.FromSeconds(45);
});
builder.Services.AddScoped<IComplaintAnalyzer, AiComplaintAnalyzer>();
builder.Services.AddScoped<IDuplicateDetector, DuplicateDetector>();

// Hangfire keeps its jobs in PostgreSQL (schema "hangfire", created on first start), so the
// escalation sweep and the daily digest survive a restart - which the in-process bus does not.
// --seed-only runs skip it: they exit before any job could run.
var seedOnly = args.Contains("--seed-only", StringComparer.OrdinalIgnoreCase);
if (!seedOnly)
{
    builder.Services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(storage => storage.UseNpgsqlConnection(connectionString)));

    builder.Services.AddHangfireServer(options =>
    {
        options.WorkerCount = 2;                      // a laptop demo, not a data centre
        options.ServerName = "fariyad-setu-api";
    });
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = JwtTokenService.ValidationParameters(jwtSecret);

        // Browsers cannot put an Authorization header on a WebSocket or EventSource request,
        // so the SignalR client sends the token as ?access_token=. Accepted on /hubs only.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = token;
                }
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization(AuthPolicies.Configure);

builder.Services.AddControllers()
    // Enums travel as their names ("CitizenApp", "P1", "Assigned"), not as integers, so the
    // JSON is readable in Swagger and the web app never has to know the numeric values.
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Fariyad Setu API",
        Version = "v1",
        Description =
            "Citizen complaint intake, AI classification, routing and SLA tracking for the " +
            "District Development Office, Botad.\n\n" +
            "**To try it:** POST /api/auth/login with a sample officer code as the username - " +
            "`OP_BOT` (inward clerk), `TAL_GP_BOT_01` (Talati), `TDO_BOT` or `DDO_BTD` - and the " +
            "demo password. Press Authorize, paste the token, then GET /api/masters/villages and " +
            "/api/masters/sub-categories for codes to file a complaint with.\n\n" +
            "All officer and village data is sample data - see docs/open-questions.md."
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste only the token - Swagger adds the 'Bearer ' prefix."
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });

    var xml = Path.Combine(AppContext.BaseDirectory, "FariyadSetu.Api.xml");
    if (File.Exists(xml)) c.IncludeXmlComments(xml);
});

// No CORS at all (Step 9 security pass). Browsers never call this API directly: every
// request comes through the web app's own origin and its proxy (web/next.config.ts), so no
// other origin needs - or gets - permission to call it from a browser.

var app = builder.Build();

// ---------------------------------------------------------------- pipeline
app.UseSerilogRequestLogging();

// Domain exceptions become the right HTTP status, in one place.
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    var feature = context.Features.Get<IExceptionHandlerFeature>();
    var error = feature?.Error;

    var (status, title) = error switch
    {
        InvalidStatusTransitionException => (StatusCodes.Status409Conflict, "That status change is not allowed"),
        NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
        ValidationFailedException => (StatusCodes.Status400BadRequest, "Invalid request"),
        RateLimitedException => (StatusCodes.Status429TooManyRequests, "Too many complaints"),
        RoutingException => (StatusCodes.Status400BadRequest, "The complaint could not be routed"),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong")
    };

    if (status == StatusCodes.Status500InternalServerError)
    {
        app.Logger.LogError(error, "Unhandled exception");
    }

    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = status,
        Title = title,
        Detail = status == StatusCodes.Status500InternalServerError
            ? "See the API log for details."
            : error?.Message
    });
}));

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<TicketHub>(TicketHub.Path);

if (app.Environment.IsDevelopment() || demoMode)
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Fariyad Setu API v1");
        c.DocumentTitle = "Fariyad Setu API";
    });
}

// What is live and what is a fallback, part by part - the web app's /system page shows it
// (Step 10). Names and states only: never a key, a URL with credentials, or any personal data.
app.MapGet("/health", async (AppDbContext db, IConfiguration config, IAiClient ai, IPushSender push, ISmsProvider sms) =>
{
    var dbOk = false;
    string? dbNote = null;
    try { dbOk = await db.Database.CanConnectAsync(); }
    catch (Exception ex) { dbNote = ex.GetType().Name; }

    object aiStatus;
    var aiUp = true;
    try { aiStatus = await ai.HealthAsync(); }
    catch (AiUnavailableException)
    {
        aiUp = false;
        aiStatus = new { status = "down", note = "complaints go to the triage queue until it is back" };
    }

    var demo = config["DEMO_MODE"]?.Equals("true", StringComparison.OrdinalIgnoreCase) ?? false;
    return Results.Ok(new
    {
        status = dbOk && aiUp ? "ok" : "degraded",
        version = typeof(Program).Assembly.GetName().Version?.ToString(),
        db = new { state = dbOk ? "live" : "down", engine = "postgresql", note = dbNote },
        demoMode = demo,
        jobs = "hangfire: escalation sweep every 15 min, pendency digest 09:00 IST, dashboard refresh every 10 min",
        ai = aiStatus,
        chat = new { state = "live", engine = "pwa", note = "our own citizen app; WhatsApp / Telegram are production stubs" },
        push = new
        {
            state = push.Enabled ? "live" : "off",
            engine = "webpush",
            note = push.Enabled ? "VAPID keys set" : "no VAPID keys - citizen messages go by SMS instead"
        },
        sms = new
        {
            state = sms is LogSmsProvider ? "fallback" : "live",
            engine = sms.Name,
            note = sms is LogSmsProvider ? "nothing is sent; every SMS is in the notification log" : "real SMS to OTP-verified citizens"
        },
        otp = new { state = demo ? "fallback" : sms is LogSmsProvider ? "off" : "live", note = demo ? "DEMO_MODE fixed code" : null },
        time = DateTimeOffset.UtcNow
    });
}).AllowAnonymous();

// ---------------------------------------------------------------- startup work
// Migrations always run; masters are seeded when the database is empty, or on --seed.
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();

    var force = args.Contains("--seed", StringComparer.OrdinalIgnoreCase);
    if (force || !await db.Branches.AnyAsync())
    {
        await scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedAsync();
    }

    if (seedOnly)
    {
        return;
    }
}

// ---------------------------------------------------------------- scheduled work
// The dashboard sits after UseAuthentication so the filter can see who is asking.
app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = new[] { new HangfireDashboardAuth(demoMode) },
    DashboardTitle = "Fariyad Setu - jobs",
    DisplayStorageConnectionString = false
});

// Cron times are Indian time: "09:00" must mean 09:00 in Botad wherever the server runs.
var india = FindIndiaTimeZone();
var recurring = app.Services.GetRequiredService<IRecurringJobManager>();

recurring.AddOrUpdate<EscalationJob>(
    EscalationJob.Id, job => job.RunAsync(), EscalationJob.Cron,
    new RecurringJobOptions { TimeZone = india });

recurring.AddOrUpdate<DashboardRefreshJob>(
    DashboardRefreshJob.Id, job => job.RunAsync(), DashboardRefreshJob.Cron,
    new RecurringJobOptions { TimeZone = india });

recurring.AddOrUpdate<PendencyDigestJob>(
    PendencyDigestJob.Id, job => job.RunAsync(), PendencyDigestJob.Cron,
    new RecurringJobOptions { TimeZone = india });

app.Logger.LogInformation(
    "Jobs scheduled ({Zone}): escalation sweep '{Sweep}', pendency digest '{Digest}'",
    india.Id, EscalationJob.Cron, PendencyDigestJob.Cron);

app.Run();

// Windows calls it "India Standard Time", Linux and macOS "Asia/Kolkata".
static TimeZoneInfo FindIndiaTimeZone()
{
    foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { }
        catch (InvalidTimeZoneException) { }
    }
    return TimeZoneInfo.Utc;
}

/// <summary>Exposed so the integration tests can spin the API up in memory.</summary>
public partial class Program { }
