using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using SkillSnap.Client;
using SkillSnap.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var apiBaseAddressSetting = builder.Configuration["ApiBaseAddress"];
var clientBaseAddress = new Uri(builder.HostEnvironment.BaseAddress);
Uri? apiBaseAddress = null;

if (Uri.TryCreate(apiBaseAddressSetting, UriKind.Absolute, out var configuredAddress)
    && (configuredAddress.Scheme == Uri.UriSchemeHttp
        || configuredAddress.Scheme == Uri.UriSchemeHttps))
{
    apiBaseAddress = configuredAddress.IsLoopback && !clientBaseAddress.IsLoopback
        ? clientBaseAddress
        : configuredAddress;
}
else if (!string.IsNullOrWhiteSpace(apiBaseAddressSetting)
    && Uri.TryCreate(
        clientBaseAddress,
        apiBaseAddressSetting,
        out var relativeAddress)
    && (relativeAddress.Scheme == Uri.UriSchemeHttp
        || relativeAddress.Scheme == Uri.UriSchemeHttps))
{
    apiBaseAddress = relativeAddress;
}
else if (string.IsNullOrWhiteSpace(apiBaseAddressSetting)
    && !clientBaseAddress.IsLoopback)
{
    apiBaseAddress = clientBaseAddress;
}

if (apiBaseAddress is null)
{
    throw new InvalidOperationException(
        "The ApiBaseAddress configuration must be an absolute HTTP(S) URI or a URI relative to the client.");
}

builder.Services.AddScoped<UserSessionService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<AccessTokenStore>();
builder.Services.AddTransient<BearerTokenHandler>();
builder.Services.AddHttpClient("AuthApi", client => client.BaseAddress = apiBaseAddress);
builder.Services.AddHttpClient("Api", client => client.BaseAddress = apiBaseAddress)
    .AddHttpMessageHandler<BearerTokenHandler>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<SkillService>();

await builder.Build().RunAsync();
