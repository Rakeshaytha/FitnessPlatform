using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FitnessPlatform.Contracts.Authentication;
using FitnessPlatform.IntegrationTests.WorkoutSessions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;

namespace FitnessPlatform.IntegrationTests;

public sealed class PasswordRecoveryIntegrationTests
{
    [Fact]
    public async Task RecoverySendsASingleUseLinkAndChangesPassword()
    {
        var pickup = Path.Combine(Path.GetTempPath(), $"reppath-recovery-{Guid.NewGuid():N}");
        try
        {
            using var factory = new RecoveryFactory(pickup);
            using var client = WorkoutSessionTestData.CreateClient(factory);
            var member = await WorkoutSessionTestData.CreateAdminAsync(factory);

            using var unknown = await client.PostAsJsonAsync("/api/auth/forgot-password",
                new ForgotPasswordRequest($"unknown-{Guid.NewGuid():N}@example.com"));
            using var known = await client.PostAsJsonAsync("/api/auth/forgot-password",
                new ForgotPasswordRequest(member.Email));
            Assert.Equal(HttpStatusCode.NoContent, unknown.StatusCode);
            Assert.Equal(unknown.StatusCode, known.StatusCode);

            var message = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(pickup, "*.eml")));
            var parts = Regex.Split(message, @"\r?\n\r?\n", RegexOptions.None, TimeSpan.FromSeconds(1));
            var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
            var link = new Uri(Regex.Match(decoded, @"http://localhost:5189/reset-password\?[^\s]+").Value);
            var parameters = QueryHelpers.ParseQuery(link.Query);
            var request = new ResetPasswordRequest(Guid.Parse(parameters["userId"].ToString()),
                parameters["token"].ToString(), "New-RepPath987!");

            using var invalid = await client.PostAsJsonAsync("/api/auth/reset-password",
                request with { Token = "invalid!" });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            using var weak = await client.PostAsJsonAsync("/api/auth/reset-password",
                request with { Password = "weak" });
            Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
            using var reset = await client.PostAsJsonAsync("/api/auth/reset-password", request);
            Assert.True(reset.StatusCode == HttpStatusCode.NoContent, await reset.Content.ReadAsStringAsync());
            using var reused = await client.PostAsJsonAsync("/api/auth/reset-password", request);
            Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);

            using var oldLogin = await client.PostAsJsonAsync("/api/auth/login",
                new { member.Email, Password = TestIdentitySeeder.TestPassword });
            Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
            using var login = await client.PostAsJsonAsync("/api/auth/login",
                new { member.Email, request.Password });
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }
        finally
        {
            foreach (var message in Directory.Exists(pickup) ? Directory.GetFiles(pickup, "*.eml") : [])
                File.Delete(message);
            if (Directory.Exists(pickup)) Directory.Delete(pickup);
        }
    }

    private sealed class RecoveryFactory(string pickup) : FitnessPlatformWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["PasswordRecovery:PickupDirectory"] = pickup,
                    ["PasswordRecovery:FromAddress"] = "recovery@example.com",
                    ["PasswordRecovery:WebBaseUrl"] = "http://localhost:5189"
                }));
        }
    }
}