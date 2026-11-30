using Backend.Application.Mapper;
using Backend.Application.Repositories;
using Backend.Application.Services;
using Backend.Application.Services.AIService;
using Backend.Application.Services.AnonymizerService;
using Backend.Application.Services.CommunicationLevelService;
using Backend.Application.Services.DiagnosisService;
using Backend.Application.Services.FamilyHistoryService;
using Backend.Application.Services.HealthTipService;
using Backend.Application.Services.MedicalHistoryEntryService;
using Backend.Application.Services.MedicationService;
using Backend.Application.Services.PatientService;
using Backend.Application.Services.SymptomService;
using Backend.Application.Services.UserService;
using Backend.Domain.Entities;
using Backend.Infrastructure.Repositories;
using Backend.Infrastructure.TextExtraction;
using Backend.Application.Services.TextExtractionService;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Reflection;
using Scalar.AspNetCore;
using Backend.Application.Services.DrugInteractionService;
using Backend.Application.Services.CheckupService;
using Backend.Api.Controller;
using Backend.Api;
using Backend.Api.Middleware;
using Backend.Application.Services.EmergencyAccessService;
using Backend.Application.Services.EmergencyAccessService.Dto;
using Backend.Application.Services.EmergencyDataService;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Backend.Infrastructure.Observability;
using Backend.Infrastructure.Identity;

var builder = WebApplication.CreateBuilder(args);

// LAN_IP from the .env in the repository root (or an environment variable), so the IP lives in one place.
// It makes the emergency portal on http://{LAN_IP}:5173 the QR code target and an allowed CORS origin.
var lanIp = LanConfig.ReadLanIp(builder.Environment.ContentRootPath);
if (!string.IsNullOrWhiteSpace(lanIp))
{
    var lanPortalUrl = $"http://{lanIp}:5173";
    var origins = builder.Configuration.GetSection("Emergency:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
    var lanSettings = new Dictionary<string, string?> { ["Emergency:PortalBaseUrl"] = lanPortalUrl };
    var allOrigins = origins.Contains(lanPortalUrl) ? origins : origins.Append(lanPortalUrl).ToArray();
    for (var i = 0; i < allOrigins.Length; i++)
    {
        lanSettings[$"Emergency:AllowedOrigins:{i}"] = allOrigins[i];
    }
    builder.Configuration.AddInMemoryCollection(lanSettings);
}

// CORS betrifft nur das Web-Frontend im Browser; die App auf iOS/Android sendet keinen Origin.
// Erlaubte Origins kommen aus "Cors:AllowedOrigins". Ohne Eintrag ist kein fremder Origin erlaubt.
// Keine Credentials nötig: Das Token geht als Authorization-Header mit, nicht als Cookie.
const string FrontendCorsPolicy = "Frontend";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

if (allowedOrigins.Any(origin => origin.Trim() == "*"))
{
    throw new InvalidOperationException("Cors:AllowedOrigins darf kein \"*\" enthalten. Bitte die Origins einzeln angeben.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyMethod()
            .AllowAnyHeader();
    });

    // The public emergency portal may only call from its own origin
    var emergencyOrigins = builder.Configuration.GetSection("Emergency:AllowedOrigins").Get<string[]>()
        ?? new[] { "http://localhost:5173" };

    options.AddPolicy(EmergencyPortalController.CorsPolicy, policy =>
    {
        policy.WithOrigins(emergencyOrigins)
            .WithMethods("GET", "POST", "DELETE")
            .WithHeaders("Content-Type", EmergencyPortalController.SessionHeader)
            // The session header forces a preflight request, caching it halves the number of calls
            .SetPreflightMaxAge(TimeSpan.FromMinutes(10));
    });
});

// Wrong values here would break the lock after failed PINs, so the app refuses to start with them
builder.Services.AddOptions<EmergencyOptions>()
    .Bind(builder.Configuration.GetSection("Emergency"))
    .Validate(o => o.MaxFailedAttempts > 0 && o.LockMinutes > 0 && o.EmergencySessionMinutes > 0
            && o.TreatmentSessionMinutes > 0 && o.OneTimeLinkHours > 0 && o.ApprovalWindowMinutes > 0,
        "All numbers in the Emergency section of appsettings.json must be greater than 0.")
    .ValidateOnStart();
builder.Services.AddMemoryCache();

// Behind a reverse proxy (HTTPS on the subdomain) every request comes from the proxy address.
// Listing the proxy here lets the rate limit and the access log see the real client address.
// Only listed proxies are trusted, otherwise anybody could fake the X-Forwarded-For header.
var trustedProxies = builder.Configuration.GetSection("Emergency:TrustedProxies").Get<string[]>() ?? Array.Empty<string>();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in trustedProxies)
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});

// Brute force protection for the portal, per IP (IPv6 per /64). The lock per emergency id is in EmergencyAccessService.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(EmergencyPortalController.LoginRateLimit, context =>
        RateLimitPartition.GetSlidingWindowLimiter(
            ClientAddress.PartitionKey(context),
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    options.AddPolicy(EmergencyPortalController.ReadRateLimit, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientAddress.PartitionKey(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 120,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.OnRejected = async (context, cancellationToken) =>
    {
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { message = "Zu viele Anfragen. Bitte kurz warten und erneut versuchen." },
            cancellationToken);
    };
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHttpClient();

// Strukturierte Logs, Health-Checks (/api/health) und Prometheus-Metriken (/metrics)
builder.AddObservability();

builder.Services.AddOptions<AiServiceOptions>()
    .Bind(builder.Configuration.GetSection(AiServiceOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddScoped<IPatientSymptomRepository, MySqlSymptomRepository>();
builder.Services.AddScoped<IPatientRepository, MySqlPatientRepository>();
builder.Services.AddScoped<ITransactionRunner, MySqlTransactionRunner>();
builder.Services.AddScoped<ISymptomDefinitionRepository, MySqlSymptomDefinitionRepository>();
builder.Services.AddScoped<IMedicationRepository, MySqlMedicationRepository>();
builder.Services.AddScoped<IMedicalHistoryEntryRepository, MySqlMedicalHistoryEntryRepository>();
builder.Services.AddScoped<IFamilyHistoryEntryRepository, MySqlFamilyHistoryEntryRepository>();
builder.Services.AddScoped<ICommunicationLevelRepository, MySqlCommunicationLevelRepository>();
builder.Services.AddScoped<IDrugInteractionRepository, MySqlDrugInteractionRepository>();

builder.Services.AddScoped<IPatientService, PatientService>();
builder.Services.AddScoped<ISymptomService, SymptomService>();
builder.Services.AddScoped<IMedicationService, MedicationService>();
builder.Services.AddScoped<IMedicalHistoryEntryService, MedicalHistoryEntryService>();
builder.Services.AddScoped<IFamilyHistoryEntryService, FamilyHistoryEntryService>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAiClient, AiClient>();
builder.Services.AddScoped<IDiagnosisExplanationService, DiagnosisExplanationService>();
builder.Services.AddScoped<IMedicalLetterInterpretationService, MedicalLetterInterpretationService>();
builder.Services.AddScoped<IMedicationScanService, MedicationScanService>();
builder.Services.AddScoped<IKnownMedicationRepository, MySqlKnownMedicationRepository>();
builder.Services.AddScoped<IKnownMedicationService, KnownMedicationService>();
builder.Services.AddScoped<IDiagnosisRepository, MySqlDiagnosisRepository>();
builder.Services.AddScoped<IDiagnosisService, DiagnosisService>();
builder.Services.AddScoped<IHealthTipService, HealthTipService>();
builder.Services.AddScoped<ICommunicationLevelService, CommunicationLevelService>();
builder.Services.AddSingleton<ITextTranslator, GTranslateTextTranslator>();
builder.Services.AddScoped<IDrugInteractionService, DrugInteractionService>();
builder.Services.AddScoped<ICheckupService, CheckupService>();

builder.Services.AddScoped<IMedicalLetterRepository, MySqlMedicalLetterRepository>();
builder.Services.AddScoped<IAnonymizerService, AnonymizerService>();
builder.Services.AddScoped<ITextExtractionService, WindowsOcrTextExtractionService>();

builder.Services.AddScoped<IEmergencyAccessRepository, MySqlEmergencyAccessRepository>();
builder.Services.AddScoped<IEmergencyAccessService, EmergencyAccessService>();
builder.Services.AddScoped<IEmergencyDataService, EmergencyDataService>();

builder.Services.AddTransient<DtoMapper>();

// Secrets stehen nicht in appsettings.json. Sie kommen in dev aus appsettings.Development.json,
// sonst aus Umgebungsvariablen (ConnectionStrings__mySqlDb, JwtSettings__Secret), siehe config/local.env.example.
var connectionString = builder.Configuration.GetConnectionString("mySqlDb");
if (string.IsNullOrEmpty(connectionString))
{
    throw new InvalidOperationException(
        $"Connection string 'mySqlDb' fehlt (Umgebung: {builder.Environment.EnvironmentName}). " +
        "Umgebungsvariable 'ConnectionStrings__mySqlDb' setzen.");
}

var jwtSecret = builder.Configuration["JwtSettings:Secret"];
// HMAC-SHA256 braucht einen Schlüssel mit mindestens 256 Bit (32 Bytes)
if (string.IsNullOrEmpty(jwtSecret) || System.Text.Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    throw new InvalidOperationException(
        $"JwtSettings:Secret fehlt oder ist kürzer als 32 Bytes (Umgebung: {builder.Environment.EnvironmentName}). " +
        "Umgebungsvariable 'JwtSettings__Secret' setzen.");
}

builder.Services.AddDbContext<MySqlDbContext>(options => options.UseMySQL(connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    // Passwort-Regeln (gelten beim Anlegen/Ändern, nicht rückwirkend für bestehende Passwörter)
    options.Password.RequiredLength = 10;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredUniqueChars = 4;

    // Sperre nach wiederholten Fehlversuchen beim Login (greift über CheckPasswordSignInAsync)
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.AllowedForNewUsers = true;

    options.SignIn.RequireConfirmedAccount = false;

}).AddEntityFrameworkStores<MySqlDbContext>()
  .AddErrorDescriber<GermanIdentityErrorDescriber>()
  .AddDefaultTokenProviders();

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(jwtSecret)),
        ValidateIssuer = false,
        ValidateAudience = false,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.FromMinutes(1)
    };
});

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();

// ValidateOnStart greift sonst erst in app.Run(), also nach der DB-Initialisierung
app.Services.GetRequiredService<IStartupValidator>().Validate();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<MySqlDbContext>();
    var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
    var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

    await DbInitializer.Initialize(context, roleManager, userManager, builder.Configuration);
}

if (args.Contains("--import-data"))
{
    using var importScope = app.Services.CreateScope();
    var importServices = importScope.ServiceProvider;
    var knownMedicationsPath = Path.Combine(app.Environment.ContentRootPath, "src", "KnownMedications");

    var csvPath = Path.Combine(knownMedicationsPath, "AlleMedikationenStrukturiert.csv");
    if (File.Exists(csvPath))
    {
        await importServices.GetRequiredService<IKnownMedicationService>().RebuildFromCsvAsync(csvPath);
        Console.WriteLine("Medikamente wurden importiert.");
    }
    else
    {
        Console.WriteLine($"CSV Datei nicht gefunden: {csvPath}");
    }

    var xmlPath = Path.Combine(knownMedicationsPath, "interaction_database.xml");
    if (File.Exists(xmlPath))
    {
        var importResult = await importServices.GetRequiredService<IDrugInteractionService>().ImportDrugDataAsync(xmlPath);
        Console.WriteLine(importResult.IsSuccess
            ? "Wechselwirkungen wurden importiert."
            : $"Import der Wechselwirkungen fehlgeschlagen: {importResult.ErrorMessage}");
    }
    else
    {
        Console.WriteLine($"XML Datei nicht gefunden: {xmlPath}");
    }

    return;
}

// Must run first, so everything after it sees the real client address
if (trustedProxies.Length > 0)
{
    app.UseForwardedHeaders();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}
else
{
    app.UseHsts();
}

app.UseObservability();

app.UseHttpsRedirection();

app.UseMiddleware<EmergencyHeadersMiddleware>();

app.UseCors(FrontendCorsPolicy);

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Liefert die laufende Version (beim Release aus dem Git-Tag gesetzt).
app.MapGet("/api/version", () => new
{
    version = typeof(Program).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
        .InformationalVersion
}).AllowAnonymous();

app.MapObservabilityEndpoints();
app.MapControllers();

app.Run();

// Wird von den Integrationstests (WebApplicationFactory<Program>) benötigt
public partial class Program { }
