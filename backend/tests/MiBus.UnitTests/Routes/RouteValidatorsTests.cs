using MiBus.Application.Geography;
using MiBus.Application.Persistence;
using MiBus.Application.Routes;

namespace MiBus.UnitTests.Routes;

public sealed class RouteValidatorsTests
{
    private const uint RowVersion = 7;

    private static readonly LineStringInput Geometry = new(
        GeoJsonLineStringInputType.LineString,
        [[-66.16, -17.40], [-66.16, -17.39]]);

    private readonly UpdateRouteRequestValidator _validator = new();

    [Fact]
    public void Update_AValidRequest_Passes()
    {
        var request = new UpdateRouteRequest(
            Geometry,
            RowVersion,
            [new RouteLandmarkInput("Plaza", new PointGeometry(GeoJsonPointType.Point, [-66.16, -17.395]))]);

        Assert.True(_validator.Validate(request).IsValid);
    }

    [Fact]
    public void Update_WithoutRowVersion_IsRejected()
    {
        var result = _validator.Validate(new UpdateRouteRequest(Geometry, RowVersion: 0));

        var error = Assert.Single(result.Errors);
        Assert.Equal("RowVersion", error.PropertyName);
        Assert.Equal(ConcurrencyRules.MissingVersionMessage, error.ErrorMessage);
    }

    [Fact]
    public void Update_WithoutRowVersionNorGeometry_ReportsBoth()
    {
        var result = _validator.Validate(new UpdateRouteRequest(null!, RowVersion: 0));

        Assert.Equal(["Geometry", "RowVersion"], result.Errors.Select(e => e.PropertyName).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(1u, true)]
    [InlineData(uint.MaxValue, true)]
    public void Publish_RequiresTheRowVersion(uint rowVersion, bool valid)
    {
        var result = new PublishRouteRequestValidator().Validate(new PublishRouteRequest(rowVersion));

        Assert.Equal(valid, result.IsValid);
        Assert.Equal(valid ? [] : ["RowVersion"], result.Errors.Select(e => e.PropertyName));
    }
}
