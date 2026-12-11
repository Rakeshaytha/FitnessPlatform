using FitnessPlatform.Application.Recipes;
using FitnessPlatform.Contracts.Recipes;
using FitnessPlatform.Infrastructure.Recipes;
using FitnessPlatform.Application.WorkoutSessions;
using FitnessPlatform.Application.DietPlanning;
using FitnessPlatform.Application.Nutrition;
using FitnessPlatform.Application.WorkoutPlans;
using FitnessPlatform.Application.Exercises;
using System.Threading.RateLimiting;
using FitnessPlatform.Api.Endpoints;
using FitnessPlatform.Infrastructure.Identity;
using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddScoped<AccountEmail>();
builder.Services.AddScoped<IExerciseCatalogStore, ExerciseCatalogStore>();
builder.Services.AddScoped<ExerciseCatalogAdminService>();
builder.Services.AddScoped<ExerciseCatalogLibraryService>();
builder.Services.AddScoped<MemberExerciseCreator>();
builder.Services.AddScoped<IMemberTrainingPlanStore, MemberTrainingPlanStore>();
builder.Services.AddScoped<MarketPublishingStore>();
builder.Services.AddScoped<IAppPreferenceStore, AppPreferenceStore>();
builder.Services.AddScoped<WorkoutSchedulingService>();
builder.Services.AddScoped<MemberTrainingPlanService>();
builder.Services.AddScoped<IDietPlanStore, DietPlanStore>();
builder.Services.AddScoped<DietPlanningService>();
builder.Services.AddScoped<IRecipeStore, RecipeStore>();
builder.Services.AddScoped<RecipeCatalog>();
builder.Services.AddHttpClient<IMasterDataSource<ImportRecipe>, WikibooksRecipeSource>(client =>
{
    client.BaseAddress = new Uri("https://en.wikibooks.org/");
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RepPathRecipeCatalog/1.0");
});
builder.Services.AddScoped<INutritionStore, NutritionStore>();
builder.Services.AddScoped<NutritionService>();
builder.Services.AddScoped<INutritionPlanningStore, NutritionPlanningStore>();
builder.Services.AddScoped<NutritionPlanning>();
builder.Services.AddScoped<ITrainerStore, PlanningDirectory>();
builder.Services.AddScoped<TrainerCatalog>();
builder.Services.AddScoped<IPlanningDirectory>(services => services.GetRequiredService<TrainerCatalog>());
builder.Services.AddScoped<MemberPlanRecommendationService>();
builder.Services.AddScoped<IAdminTrainingStore, AdminTrainingStore>();
builder.Services.AddScoped<AdminTrainingService>();
builder.Services.AddScoped<AdminTrainingEditor>();
builder.Services.AddScoped<IWorkoutSessionChangeStore, WorkoutSessionChangeStore>();
builder.Services.AddScoped<WorkoutSessionChanges>();
builder.Services.AddScoped<DirectExerciseLogging>();
builder.Services.AddScoped<WorkoutSessionReports>();

// Register OpenAPI
builder.Services.AddOpenApi();

// Register centralized server time provider.
builder.Services.AddSingleton<TimeProvider>(
    TimeProvider.System);

// Register SQL Server database context
builder.Services.AddDbContext<FitnessPlatformDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("FitnessPlatformDb")
        ?? throw new InvalidOperationException(
            "Connection string 'FitnessPlatformDb' is missing.")));

// Configure JWT authentication
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT signing key is missing.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT issuer is missing.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT audience is missing.");

var jwtKeyBytes = Convert.FromBase64String(jwtKey);

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "JWT signing key must contain at least 32 bytes.");
}

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                if (!Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId))
                {
                    context.Fail("Invalid account.");
                    return;
                }

                var database = context.HttpContext.RequestServices.GetRequiredService<FitnessPlatformDbContext>();
                if (!await database.Users.AsNoTracking().AnyAsync(user => user.Id == userId && user.IsActive,
                        context.HttpContext.RequestAborted))
                    context.Fail("Account unavailable.");
            }
        };

        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtIssuer,

                ValidateAudience = true,
                ValidAudience = jwtAudience,

                ValidateIssuerSigningKey = true,
                IssuerSigningKey =
                    new SymmetricSecurityKey(jwtKeyBytes),

                ValidateLifetime = true,

                RequireExpirationTime = true,
                RequireSignedTokens = true,

                ClockSkew = TimeSpan.FromSeconds(30),

                NameClaimType = "name",
                RoleClaimType = "role"
            };
    });

builder.Services.AddAuthorization();
builder.Services.ConfigureHttpClientDefaults(http =>
    http.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        SslOptions = { EnabledSslProtocols = System.Security.Authentication.SslProtocols.Tls12 }
    }));
builder.Services.AddHttpClient("GooglePlaces", client => client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromMinutes(30));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(WorkoutAiEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 6, Window = TimeSpan.FromMinutes(5) }));
    options.AddPolicy(GoogleLoginEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(5) }));
    options.AddPolicy(TrainerPlanRequests.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(15) }));
    options.AddPolicy("privacy-deletion-status", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));
    options.AddPolicy(PasswordRecoveryEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));
    options.AddPolicy(MemberSupportEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(15) }));
});
// Register data protection required by Identity token providers
builder.Services.AddDataProtection();


// Register ASP.NET Core Identity
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        // Password requirements
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequiredLength = 12;

        // Account lockout
        options.Lockout.DefaultLockoutTimeSpan =
            TimeSpan.FromMinutes(15);

        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;

        // User requirements
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddSignInManager()
    .AddEntityFrameworkStores<FitnessPlatformDbContext>()
    .AddDefaultTokenProviders();

var app = builder.Build();

// Initialize application roles
// Initialize development identity data
if (app.Environment.IsDevelopment() &&
    !app.Configuration.GetValue<bool>("IntegrationTesting:Enabled"))
{
    using var scope = app.Services.CreateScope();

    var roleManager = scope.ServiceProvider
        .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

    await IdentityRoleSeeder.SeedRolesAsync(roleManager);

    var userManager = scope.ServiceProvider
        .GetRequiredService<UserManager<ApplicationUser>>();

    var adminEmail = app.Configuration["BootstrapAdmin:Email"];
    var adminPassword = app.Configuration["BootstrapAdmin:Password"];

    if (!string.IsNullOrWhiteSpace(adminEmail) &&
        !string.IsNullOrWhiteSpace(adminPassword))
    {
        var existingAdmin = await userManager.FindByEmailAsync(adminEmail);

        if (existingAdmin != null)
        {
            if (!await userManager.IsInRoleAsync(existingAdmin, "Admin"))
            {
                throw new InvalidOperationException(
                    "Bootstrap administrator email belongs to an existing non-admin account.");
            }

            var resetRequested = string.Equals(
                app.Configuration["BootstrapAdmin:ResetPasswordOnce"],
                "true",
                StringComparison.OrdinalIgnoreCase);

            if (resetRequested)
            {
                var resetToken = await userManager.GeneratePasswordResetTokenAsync(
                    existingAdmin);

                var resetResult = await userManager.ResetPasswordAsync(
                    existingAdmin,
                    resetToken,
                    adminPassword);

                if (!resetResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        "Administrator password reset failed: " +
                        string.Join("; ", resetResult.Errors.Select(x => x.Description)));
                }

                await userManager.ResetAccessFailedCountAsync(existingAdmin);

                Console.WriteLine(
                    "Development administrator password reset completed.");
            }
        }
        else
        {
            await AdminAccountSeeder.SeedAdminAsync(
                userManager,
                adminEmail,
                adminPassword);
        }
    }
}

// Configure HTTP pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// JWT Authentication
app.UseAuthentication();

// Role-based Authorization
app.UseStaticFiles();
app.UseAuthorization();
app.UseRateLimiter();

// Health check endpoint
app.MapGet("/api/health", () =>
{
    return Results.Ok(new
    {
        Status = "Healthy",
        Application = "FitnessPlatform",
        Timestamp = DateTime.UtcNow
    });
});

// Profile endpoints
app.MapProfileEndpoints();
app.MapMemberPlanningIntake();
app.MapNearbyGyms();
app.MapPlanningCatalog();
app.MapNutrition();
app.MapNutritionPlanning();
app.MapRecipes();
app.MapMasterOptions();
app.MapFitnessGoalEndpoints();
app.MapUserFitnessGoalEndpoints();
app.MapWorkoutPreferenceEndpoints();
app.MapDietaryPreferenceEndpoints();
app.MapOnboardingEndpoints();
app.MapExerciseEndpoints();
app.MapAuthEndpoints();
app.MapExerciseLibraryEndpoints();
app.MapWorkoutPlanEndpoints();
app.MapMemberWorkoutPlanAssignmentEndpoints();
app.MapMemberAppSettings();
app.MapMemberPrivacy();
app.MapMarketPublishing();
app.MapMemberSupport();
app.MapAccountDeletion();
// Register member workout execution endpoints.
app.MapWorkoutSessionEndpoints();
app.MapWorkoutAi();

app.Run();
public partial class Program
{
}