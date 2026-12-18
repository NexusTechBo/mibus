using System.Text.Json.Serialization;
using FluentValidation;
using MiBus.Api.Administration;
using MiBus.Api.Auth;
using MiBus.Api.Bootstrap;
using MiBus.Api.Errors;
using MiBus.Api.Health;
using MiBus.Api.Http;
using MiBus.Api.Identity;
using MiBus.Api.OpenApi;
using MiBus.Api.Public;
using MiBus.Api.Seeding;
using MiBus.Api.Shifts;
using MiBus.Api.Tenancy;
using MiBus.Api.Tracking;
using MiBus.Application;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Login;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Application.Public;
using MiBus.Application.Tracking;
using MiBus.Infrastructure.Geography;
using MiBus.Infrastructure.Identity;
using MiBus.Infrastructure.Reports;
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
builder.Services.AddReadinessChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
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
    filter: result => result.ValidatorType.Namespace != typeof(PositionBatchValidator).Namespace);

builder.Services.AddMiBusAuthentication(builder.Environment);
builder.Services.AddAuthRateLimiting();
builder.Services.AddTracking(builder.Environment, builder.Configuration);
builder.Services.AddTenancyAndPersistence();
builder.Services.AddGeography();
builder.Services.AddIdentityLogin();
builder.Services.AddIdentityInfrastructure();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<ICurrentDriver, HttpCurrentDriver>();
builder.Services.AddCentralAdministration();
builder.Services.AddOperationsReports();
builder.Services.AddPlatformAdministration();
builder.Services.AddPublicInformation();
builder.Services.AddPublicAccess();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddCors(options => options.AddPolicy(DevPanelCorsPolicy, policy => policy
        .WithOrigins("http://localhost:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()
        .WithExposedHeaders("Retry-After", "Content-Disposition")));
}

if (CreatePlatformAdminCommand.IsRequested(args))
{
    Environment.ExitCode = await CreatePlatformAdminCommand.RunAsync(builder, args, Console.Out, Console.Error);
    return;
}

if (SeedCommand.IsRequested(args))
{
    Environment.ExitCode = await SeedCommand.RunAsync(builder, Console.Out, Console.Error);
    return;
}

if (LoadSeedCommand.IsRequested(args))
{
    Environment.ExitCode = await LoadSeedCommand.RunAsync(builder, args, Console.Out, Console.Error);
    return;
}

if (HistorySeedCommand.IsRequested(args))
{
    Environment.ExitCode = await HistorySeedCommand.RunAsync(builder, args, Console.Out, Console.Error);
    return;
}

if (DevDriverTokenCommand.IsRequested(args))
{
    Environment.ExitCode = await DevDriverTokenCommand.RunAsync(builder, args, Console.Out, Console.Error);
    return;
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseCors(DevPanelCorsPolicy);
}

app.UseExceptionHandler();
app.UsePublicCompression();

app.UseStatusCodePages();
app.UseMiddleware<RequestSizeLimitMiddleware>();
app.UseMiddleware<OriginCheckMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapReadinessChecks();
app.MapAuthEndpoints();
app.MapDriverAuthEndpoints();
app.MapDriverShiftEndpoints();
app.MapAdministrationEndpoints();
app.MapPublicEndpoints();
app.MapHub<TrackingHub>(TrackingHub.Path, options => options.CloseOnAuthenticationExpiration = true);

app.Run();

public partial class Program;
