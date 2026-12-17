using MiBus.Application.Geography;
using MiBus.Application.Zones;

namespace MiBus.UnitTests.Zones;

public sealed class ZoneValidatorsTests
{
    private static readonly PolygonGeometry Square = new(
        GeoJsonPolygonType.Polygon,
        [[[-66.16, -17.40], [-66.15, -17.40], [-66.15, -17.39], [-66.16, -17.39], [-66.16, -17.40]]]);

    [Fact]
    public void Create_DoesNotAskForAVersion() =>
        Assert.True(new CreateZoneRequestValidator().Validate(new CreateZoneRequest("Cercado", Square)).IsValid);

    [Fact]
    public void Update_WithoutVersion_IsRejectedOnlyOnVersion()
    {
        var result = new UpdateZoneRequestValidator().Validate(new UpdateZoneRequest("Cercado", Square, 0));

        var error = Assert.Single(result.Errors);
        Assert.Equal(nameof(UpdateZoneRequest.Version), error.PropertyName);
        Assert.Equal("Falta la versión del registro. Vuelva a cargarlo e intente de nuevo.", error.ErrorMessage);
    }

    [Fact]
    public void Update_WithVersion_IsValid() =>
        Assert.True(new UpdateZoneRequestValidator().Validate(new UpdateZoneRequest("Cercado", Square, 42)).IsValid);

    [Fact]
    public void Update_KeepsTheFieldRulesOfCreate()
    {
        var result = new UpdateZoneRequestValidator().Validate(new UpdateZoneRequest(" ", null!, 0));

        Assert.Equal(
            [nameof(UpdateZoneRequest.Name), nameof(UpdateZoneRequest.Geometry), nameof(UpdateZoneRequest.Version)],
            result.Errors.Select(error => error.PropertyName));
    }

    [Fact]
    public void Create_WithHoles_IsRejectedOnGeometry()
    {
        var withHole = Square with { Coordinates = [Square.Coordinates[0], Square.Coordinates[0]] };

        var result = new CreateZoneRequestValidator().Validate(new CreateZoneRequest("Cercado", withHole));

        Assert.Equal(nameof(CreateZoneRequest.Geometry), Assert.Single(result.Errors).PropertyName);
    }
}
