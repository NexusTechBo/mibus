using System.Text.Json.Serialization;
using MiBus.Api.Auth;
using MiBus.Api.Tracking;

const string DevPanelCorsPolicy = "DevPanel";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // Números solo como números: el OpenAPI declara "integer"/"number" (no "integer|string") para los clientes generados.
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    // Un campo obligatorio ausente (p. ej. "latitude" en vez de "lat") es 400, no un 0 silencioso.
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
});

builder.Services.AddMiBusAuthentication(builder.Environment);
builder.Services.AddTracking(builder.Environment);

if (builder.Environment.IsDevelopment())
{
    // Página /dev/tracking del panel (ng serve) con @microsoft/signalr, que envía credenciales.
    builder.Services.AddCors(options => options.AddPolicy(DevPanelCorsPolicy, policy => policy
        .WithOrigins("http://localhost:4200")
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials()));
}

var app = builder.Build();

// Después de Build para ver la configuración completa (incluida la que agregan las pruebas).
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
app.MapDriverPositionEndpoints();
app.MapHub<TrackingHub>(TrackingHub.Path);

if (app.Environment.IsDevelopment())
{
    app.MapPocEndpoints();
}

app.Run();

/// <summary>Punto de entrada de la API; público para <c>WebApplicationFactory</c> en las pruebas de integración.</summary>
public partial class Program;
