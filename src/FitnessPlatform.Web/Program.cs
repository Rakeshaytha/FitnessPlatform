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
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
