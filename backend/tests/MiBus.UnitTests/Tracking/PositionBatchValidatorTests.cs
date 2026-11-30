using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class PositionBatchValidatorTests
{
    private readonly PositionBatchValidator _validator = new();

    [Fact]
    public void Validate_ValidBatch_HasNoErrors()
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(1), Position(2), Position(3)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_RepeatedConsecutiveSeq_IsValid()
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(1), Position(1), Position(2)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_EmptySessionId_Fails()
    {
        var result = _validator.Validate(Batch(Guid.Empty, Position(1)));

        Assert.Contains(result.Errors, error => error.PropertyName == "sessionId");
    }

    [Fact]
    public void Validate_NoPositions_Fails()
    {
        var result = _validator.Validate(Batch(Guid.NewGuid()));

        var error = Assert.Single(result.Errors);
        Assert.Equal("positions", error.PropertyName);
    }

    [Fact]
    public void Validate_NullPositions_Fails()
    {
        var result = _validator.Validate(new PositionBatch(Guid.NewGuid(), null!));

        var error = Assert.Single(result.Errors);
        Assert.Equal("positions", error.PropertyName);
    }

    [Fact]
    public void Validate_MaxPositions_IsValid()
    {
        var positions = Enumerable.Range(1, PositionBatchValidator.MaxPositions).Select(seq => Position(seq)).ToArray();

        Assert.True(_validator.Validate(Batch(Guid.NewGuid(), positions)).IsValid);
    }

    [Fact]
    public void Validate_MoreThanMaxPositions_Fails()
    {
        var positions = Enumerable.Range(1, PositionBatchValidator.MaxPositions + 1).Select(seq => Position(seq)).ToArray();

        var error = Assert.Single(_validator.Validate(Batch(Guid.NewGuid(), positions)).Errors);
        Assert.Equal("positions", error.PropertyName);
    }

    [Fact]
    public void Validate_UnorderedSeq_Fails()
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(2), Position(1)));

        var error = Assert.Single(result.Errors);
        Assert.Equal("positions", error.PropertyName);
        Assert.Contains("ordenadas", error.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0.0, 0.0)]
    [InlineData(200.0, 359.99)]
    [InlineData(null, 90.0)]
    [InlineData(35.0, null)]
    public void Validate_OptionalSpeedAndHeading_NullOrInRange_IsValid(double? speedKmh, double? heading)
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(1, speedKmh: speedKmh, heading: heading)));

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(-1.0, 360.0)]
    [InlineData(201.0, -5.0)]
    public void Validate_SpeedOrHeadingOutOfRange_IsNotStructural_IsValid(double speedKmh, double heading)
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(1, speedKmh: speedKmh, heading: heading)));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validate_DefaultRecordedAt_Fails()
    {
        var result = _validator.Validate(Batch(Guid.NewGuid(), Position(1), Position(2, recordedAt: default(DateTimeOffset))));

        var error = Assert.Single(result.Errors);
        Assert.Equal("positions[1].recordedAt", error.PropertyName);
    }

    [Fact]
    public void Validate_NullPosition_Fails()
    {
        var result = _validator.Validate(new PositionBatch(Guid.NewGuid(), [Position(1), null!]));

        Assert.Contains(result.Errors, error => error.PropertyName.StartsWith("positions[", StringComparison.Ordinal));
    }
}
