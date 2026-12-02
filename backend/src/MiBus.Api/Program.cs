using System.Text.Json.Serialization;
using FluentValidation;
using MiBus.Api.Auth;
using MiBus.Api.Identity;
using MiBus.Api.OpenApi;
using MiBus.Api.Tenancy;
using MiBus.Api.Tracking;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Infrastructure.Identity;
using Microsoft.OpenApi;

const string DevPanelCorsPolicy = "DevPanel";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options =>
{
    options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_0;
    options.AddDocumentTransformer<NullableReferenceSchemaTransformer>();
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "MiBus API";
        document.Info.Version = "v1";
        document.Servers = [];
        return Task.CompletedTask;
    });
});
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    var serializer = options.SerializerOptions;
    serializer.Converters.Add(new JsonStringEnumConverter());
    serializer.NumberHandling = JsonNumberHandling.Strict;
    serializer.RespectRequiredConstructorParameters = true;
    serializer.RespectNullableAnnotations = true;
});
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>(
    ServiceLifetime.Singleton,
    filter: result => result.ValidatorType.Namespace == typeof(LoginRequestValidator).Namespace);

builder.Services.AddMiBusAuthentication(builder.Environment);
builder.Services.AddAuthRateLimiting();
builder.Services.AddTracking(builder.Environment);
builder.Services.AddTenancyAndPersistence();
builder.Services.AddIdentityLogin();
builder.Services.AddIdentityInfrastructure();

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
app.UseMiddleware<OriginCheckMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapDriverAuthEndpoints();
app.MapHub<TrackingHub>(TrackingHub.Path);

if (app.Environment.IsDevelopment())
{
    app.MapPocEndpoints();
}

app.Run();

public partial class Program;
