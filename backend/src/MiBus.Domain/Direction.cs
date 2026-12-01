using System.Text.Json.Serialization;

namespace MiBus.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<Direction>))]
public enum Direction
{
    Outbound,

    Inbound,
}
