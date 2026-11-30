using System.Net.Http.Headers;
using System.Net.Http.Json;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.IntegrationTests.Tracking;

/// <summary>Datos ficticios de la PoC (los de appsettings.Development.json) y ayudas para enviar lotes.</summary>
internal static class PocData
{
    public const string Bus1Token = "poc-bus-1";
    public const string Bus2Token = "poc-bus-2";

    /// <summary>Dispositivo extra solo de pruebas, en otra línea (sentido Outbound).</summary>
    public const string OtherLineToken = "test-bus-3";

    public static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid Line105 = Guid.Parse("00000000-0000-0000-0000-000000000105");
    public static readonly Guid OtherLine = Guid.Parse("00000000-0000-0000-0000-000000000999");
    public static readonly Guid Bus1 = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public static readonly Guid Bus2 = Guid.Parse("00000000-0000-0000-0000-00000000b002");
    public static readonly Guid OtherLineBus = Guid.Parse("00000000-0000-0000-0000-00000000b003");

    /// <summary>Configuración que agrega <see cref="OtherLineToken"/>.</summary>
    public static readonly IReadOnlyDictionary<string, string> OtherLineDeviceSettings = new Dictionary<string, string>
    {
        [$"Poc:Devices:{OtherLineToken}:TenantId"] = TenantId.ToString(),
        [$"Poc:Devices:{OtherLineToken}:BusId"] = OtherLineBus.ToString(),
        [$"Poc:Devices:{OtherLineToken}:LineId"] = OtherLine.ToString(),
        [$"Poc:Devices:{OtherLineToken}:Direction"] = "Outbound",
    };

    public static PositionDto Position(
        long seq,
        DateTimeOffset recordedAt,
        double lat = -17.3935,
        double accuracyM = 8.5,
        double? speedKmh = 23.4,
        double? heading = 270) =>
        new(seq, lat, -66.1570, accuracyM, recordedAt, speedKmh, heading);

    public static PositionBatch Batch(params PositionDto[] positions) => new(Guid.NewGuid(), positions);

    public static async Task<HttpResponseMessage> PostPositionsAsync(
        HttpClient client,
        string? token,
        object batch,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/driver/positions")
        {
            Content = JsonContent.Create(batch),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>Envía un lote por HTTP y exige 200.</summary>
    public static async Task<PositionBatchResult> SendAsync(
        HttpClient client,
        string token,
        PositionBatch batch,
        CancellationToken cancellationToken)
    {
        using var response = await PostPositionsAsync(client, token, batch, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PositionBatchResult>(cancellationToken))!;
    }
}
