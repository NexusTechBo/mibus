using System.Text.Json.Serialization;
using MiBus.Api.Auth;
using MiBus.Api.Tenancy;
using MiBus.Api.Tracking;

const string DevPanelCorsPolicy = "DevPanel";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddMiBusAuthentication(builder.Environment);
builder.Services.AddTracking(builder.Environment);
builder.Services.AddTenancyAndPersistence();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddCors(options => options.AddPolicy(DevPanelCorsPolicy, policy => policy
        .WithOrigins("http://localhost:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
}

var app = builder.Build();

AuthenticationSetup.EnsurePocDevicesOnlyInDevelopment(app.Configuration, app.Environment);
AuthenticationSetup.WarnAboutWeakPocTokens(app);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseCors(DevPanelCorsPolicy);
}
else
{
    app.UseExceptionHandler();
}

app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapHub<TrackingHub>(TrackingHub.Path);

if (app.Environment.IsDevelopment())
{
    app.MapPocEndpoints();
}

app.Run();

public partial class Program;
