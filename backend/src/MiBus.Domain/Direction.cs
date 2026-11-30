using System.Text.Json.Serialization;

namespace MiBus.Domain;

/// <summary>
/// Sentido de circulación de un bus sobre la ruta de su línea.
/// Se serializa como texto (<c>"Outbound"</c> / <c>"Inbound"</c>) en JSON, SignalR y OpenAPI.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<Direction>))]
public enum Direction
{
    /// <summary>Ida.</summary>
    Outbound,

    /// <summary>Vuelta.</summary>
    Inbound,
}
