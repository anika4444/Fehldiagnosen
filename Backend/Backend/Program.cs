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
using Scalar.AspNetCore;
using Backend.Application.Services.DrugInteractionService;
using Backend.Application.Services.CheckupService;
using Backend.Infrastructure.Identity;

var builder = WebApplication.CreateBuilder(args);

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
});

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHttpClient();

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
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IDrugInteractionService, DrugInteractionService>();
builder.Services.AddScoped<ICheckupService, CheckupService>();

builder.Services.AddScoped<IMedicalLetterRepository, MySqlMedicalLetterRepository>();
builder.Services.AddScoped<IAnonymizerService, AnonymizerService>();
builder.Services.AddScoped<ITextExtractionService, WindowsOcrTextExtractionService>();

builder.Services.AddTransient<DtoMapper>();

var connectionString = builder.Configuration.GetConnectionString("mySqlDb");
if (string.IsNullOrEmpty(connectionString))
{
    throw new InvalidOperationException("Connection string 'mySqlDb' not found.");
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
        IssuerSigningKey = new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(
            builder.Configuration.GetSection("JwtSettings")["Secret"])
        ),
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseHttpsRedirection();

app.UseCors(FrontendCorsPolicy);

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
