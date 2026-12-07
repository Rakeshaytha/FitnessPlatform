using FitnessPlatform.Web;
using FitnessPlatform.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddHttpClient("MemberWorkout", client =>
{
    var apiBaseUrl = builder.Configuration["FitnessApi:BaseUrl"]
        ?? "https://localhost:7278/";
    client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/", UriKind.Absolute);
    client.Timeout = TimeSpan.FromSeconds(20);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

builder.Services.AddScoped(services => new MemberWorkoutApi(
    services.GetRequiredService<IHttpClientFactory>().CreateClient("MemberWorkout"),
    services.GetRequiredService<Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage.ProtectedSessionStorage>()));

builder.Services.AddKeyedScoped<MemberWorkoutApi>("admin", (services, _) => new MemberWorkoutApi(
    services.GetRequiredService<IHttpClientFactory>().CreateClient("MemberWorkout"),
    services.GetRequiredService<Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage.ProtectedSessionStorage>(),
    "Admin", "fitness-admin-login"));

builder.Services.AddKeyedScoped<MemberWorkoutApi>("privacy", (services, _) => new MemberWorkoutApi(
    services.GetRequiredService<IHttpClientFactory>().CreateClient("MemberWorkout"),
    services.GetRequiredService<Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage.ProtectedSessionStorage>(),
    "PrivacyOfficer", "fitness-privacy-login"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapGet("/exercise-media/{file}", async (string file, IHttpClientFactory clients, CancellationToken ct) =>
{
    var path = FitnessPlatform.Contracts.Exercises.PhotoReference.CatalogDirectory + file;
    if (!FitnessPlatform.Contracts.Exercises.PhotoReference.IsCatalogAsset(path)) return Results.NotFound();
    using var response = await clients.CreateClient("MemberWorkout").GetAsync(path, ct);
    if (!response.IsSuccessStatusCode) return Results.NotFound();
    var content = await response.Content.ReadAsByteArrayAsync(ct);
    return Results.File(content, file.EndsWith(".gif", StringComparison.Ordinal) ? "image/gif" : "image/jpeg");
});
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
