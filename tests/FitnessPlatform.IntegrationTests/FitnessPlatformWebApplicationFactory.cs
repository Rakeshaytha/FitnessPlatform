using FitnessPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FitnessPlatform.IntegrationTests;

public class FitnessPlatformWebApplicationFactory
    : WebApplicationFactory<Program>
{
    internal static string TestDatabaseName { get; } = $"FitnessPlatformIntegrationTestsDb_{Guid.NewGuid():N}";
    private const string TestServer = @"(localdb)\MSSQLLocalDB";
    private static readonly string TestConnectionString =
        $"Server={TestServer};Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=True;";
    private static readonly Lazy<bool> DatabaseReady = new(() =>
    {
        var options = new DbContextOptionsBuilder<FitnessPlatformDbContext>()
            .UseSqlServer(TestConnectionString).Options;
        using var db = new FitnessPlatformDbContext(options);
        db.Database.Migrate();
        return true;
    });

    private readonly IInterceptor? _interceptor;

    private readonly TimeProvider? _timeProvider;
    public FitnessPlatformWebApplicationFactory()
    {
    }

    public FitnessPlatformWebApplicationFactory(
        IInterceptor interceptor)
    {
        _interceptor = interceptor;
    }

    public FitnessPlatformWebApplicationFactory(
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        _timeProvider = timeProvider;
    }

    public FitnessPlatformWebApplicationFactory(
        IInterceptor interceptor,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(interceptor);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _interceptor = interceptor;
        _timeProvider = timeProvider;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting(
      "IntegrationTesting:Enabled",
      "true");

        builder.UseSetting("ConnectionStrings:FitnessPlatformDb", TestConnectionString);

        builder.UseSetting(
            "Jwt:Issuer",
            "FitnessPlatform.IntegrationTests");

        builder.UseSetting(
            "Jwt:Audience",
            "FitnessPlatform.IntegrationTests");
        builder.UseSetting("Jwt:ExpirationMinutes", "60");

        builder.UseSetting(
            "Jwt:Key",
            Convert.ToBase64String(
                Enumerable.Repeat((byte)42, 64).ToArray()));

        builder.ConfigureServices(services =>
        {
            // Override server time only when explicitly requested
            // by an integration test.
            if (_timeProvider is not null)
            {
                services.RemoveAll<TimeProvider>();

                services.AddSingleton<TimeProvider>(
                    _timeProvider);
            }

            services.RemoveAll<DbContextOptions<FitnessPlatformDbContext>>();
            services.RemoveAll<FitnessPlatformDbContext>();
            _ = DatabaseReady.Value;

            services.AddDbContext<FitnessPlatformDbContext>(options =>
            {
                options.UseSqlServer(TestConnectionString);

                if (_interceptor is not null)
                {
                    options.AddInterceptors(_interceptor);
                }
            });
        });
    }
}