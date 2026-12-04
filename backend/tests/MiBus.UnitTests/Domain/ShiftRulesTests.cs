using MiBus.Application.Common;
using MiBus.Domain;
using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Shifts;

namespace MiBus.UnitTests.Domain;

public sealed class ShiftRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid OutboundRoute = Guid.CreateVersion7();
    private static readonly Guid InboundRoute = Guid.CreateVersion7();

    [Fact]
    public void Start_OpensTheFirstTripWithTheRouteOfTheDirection()
    {
        var shift = Start(Direction.Inbound, InboundRoute);

        Assert.Equal(ShiftStatus.Active, shift.Status);
        Assert.True(shift.IsActive);
        Assert.Null(shift.EndedAt);
        var trip = Assert.Single(shift.Trips);
        Assert.Equal((1, Direction.Inbound, InboundRoute, Now, (DateTimeOffset?)null), (trip.Sequence, trip.Direction, trip.RouteId, trip.StartedAt, trip.EndedAt));
        Assert.Same(trip, shift.CurrentTrip);
        Assert.Equal(shift.Id, trip.ShiftId);
    }

    [Fact]
    public void Start_NormalizesTheStartToUtc()
    {
        var shift = Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Direction.Outbound, OutboundRoute, new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.FromHours(-4)));

        Assert.Equal(TimeSpan.Zero, shift.StartedAt.Offset);
        Assert.Equal(Now, shift.StartedAt);
    }

    [Fact]
    public void Start_WithInvalidData_Throws()
    {
        Assert.Throws<DomainException>(() => Shift.Start(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Direction.Outbound, OutboundRoute, Now));
        Assert.Throws<DomainException>(() => Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), (Direction)9, OutboundRoute, Now));
        Assert.Throws<DomainException>(() => Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Direction.Outbound, Guid.Empty, Now));
        Assert.Throws<DomainException>(() => Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Direction.Outbound, OutboundRoute, Now, Guid.Empty));
    }

    [Fact]
    public void SwitchDirection_ClosesTheCurrentTripAndOpensTheNextOne()
    {
        var shift = Start();

        Assert.True(shift.SwitchDirection(Direction.Inbound, InboundRoute, Now.AddMinutes(40)));

        Assert.Equal(2, shift.Trips.Count);
        Assert.Equal(Now.AddMinutes(40), shift.Trips[0].EndedAt);
        var current = shift.CurrentTrip!;
        Assert.Equal((2, Direction.Inbound, InboundRoute, Now.AddMinutes(40)), (current.Sequence, current.Direction, current.RouteId, current.StartedAt));
    }

    [Fact]
    public void SwitchDirection_ToTheCurrentDirection_IsIdempotent()
    {
        var shift = Start();

        Assert.False(shift.SwitchDirection(Direction.Outbound, OutboundRoute, Now.AddMinutes(5)));

        Assert.Single(shift.Trips);
        Assert.Null(shift.Trips[0].EndedAt);
    }

    [Fact]
    public void SwitchDirection_WithAClockBeforeTheTripStart_NeverGoesBackInTime()
    {
        var shift = Start();

        shift.SwitchDirection(Direction.Inbound, InboundRoute, Now.AddMinutes(-3));

        Assert.Equal(Now, shift.Trips[0].EndedAt);
        Assert.Equal(Now, shift.Trips[1].StartedAt);
    }

    [Fact]
    public void SwitchDirection_OnAClosedShift_Throws()
    {
        var shift = Start();
        shift.End(Now.AddHours(1));

        Assert.Throws<DomainException>(() => shift.SwitchDirection(Direction.Inbound, InboundRoute, Now.AddHours(2)));
    }

    [Fact]
    public void End_ClosesTheShiftAndTheOpenTrip_AndIsIdempotent()
    {
        var shift = Start();
        shift.SwitchDirection(Direction.Inbound, InboundRoute, Now.AddMinutes(30));

        Assert.True(shift.End(Now.AddHours(1)));
        Assert.False(shift.End(Now.AddHours(2)));

        Assert.Equal((ShiftStatus.Ended, (DateTimeOffset?)Now.AddHours(1)), (shift.Status, shift.EndedAt));
        Assert.All(shift.Trips, trip => Assert.NotNull(trip.EndedAt));
        Assert.Equal(Now.AddHours(1), shift.Trips[1].EndedAt);
        Assert.Null(shift.CurrentTrip);
        Assert.False(shift.ForceClose(Now.AddHours(3), Guid.NewGuid(), "tarde"));
        Assert.Equal(ShiftStatus.Ended, shift.Status);
    }

    [Fact]
    public void ForceClose_RecordsWhoClosedItAndTheNote()
    {
        var shift = Start();
        var userId = Guid.NewGuid();

        Assert.True(shift.ForceClose(Now.AddMinutes(10), userId, "  Bus   con falla  "));

        Assert.Equal((ShiftStatus.ForceClosed, (Guid?)userId, "Bus con falla"), (shift.Status, shift.ClosedByUserId, shift.CloseNote));
        Assert.Throws<DomainException>(() => Start().ForceClose(Now, Guid.Empty, null));
        Assert.Throws<DomainException>(() => Start().ForceClose(Now, null, new string('x', Shift.CloseNoteMaxLength + 1)));
    }

    [Fact]
    public void Replace_ClosesTheShiftAsReplaced()
    {
        var shift = Start();

        Assert.True(shift.Replace(Now.AddMinutes(5)));

        Assert.Equal((ShiftStatus.Replaced, (Guid?)null), (shift.Status, shift.ClosedByUserId));
        Assert.False(shift.Replace(Now.AddMinutes(6)));
    }

    [Fact]
    public void Close_BeforeTheStart_EndsAtTheStart()
    {
        var shift = Start();

        shift.End(Now.AddMinutes(-1));

        Assert.Equal(Now, shift.EndedAt);
    }

    [Fact]
    public void OccupancyReport_RequiresAnActiveShiftAndAValidLevel()
    {
        var shift = Start();

        var report = OccupancyReport.Report(shift, OccupancyLevel.Seats, Now.AddMinutes(1));
        Assert.Equal((shift.Id, OccupancyLevel.Seats), (report.ShiftId, report.Level));
        Assert.Throws<DomainException>(() => OccupancyReport.Report(shift, (OccupancyLevel)7, Now));
        shift.End(Now.AddMinutes(2));
        Assert.Throws<DomainException>(() => OccupancyReport.Report(shift, OccupancyLevel.Full, Now.AddMinutes(3)));
    }

    [Theory]
    [InlineData("2026-12-03T03:59:59Z", "2026-12-02", false)]
    [InlineData("2026-12-03T04:00:00Z", "2026-12-02", true)]
    [InlineData("2026-12-03T04:00:00Z", "2026-12-03", false)]
    public void License_ExpiresAtMidnightOfLaPaz(string utcNow, string expiresOn, bool expired)
    {
        var today = BoliviaTime.Today(new FixedTime(DateTimeOffset.Parse(utcNow, System.Globalization.CultureInfo.InvariantCulture)));

        Assert.Equal(expired, Driver.IsLicenseExpired(DateOnly.Parse(expiresOn, System.Globalization.CultureInfo.InvariantCulture), today));
    }

    [Theory]
    [InlineData("2027-01-02", true)]
    [InlineData("2027-01-03", false)]
    [InlineData("2026-12-01", true)]
    public void License_IsExpiringSoonFromThirtyDaysBefore(string expiresOn, bool soon)
    {
        var today = new DateOnly(2026, 12, 3);

        Assert.Equal(soon, Driver.IsLicenseExpiringSoon(DateOnly.Parse(expiresOn, System.Globalization.CultureInfo.InvariantCulture), today));
    }

    [Fact]
    public void BoliviaStartOfDay_IsFourInTheMorningUtc()
    {
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 4, 0, 0, TimeSpan.Zero), BoliviaTime.StartOfDay(new DateOnly(2026, 12, 3)));
    }

    [Fact]
    public void AutoClose_ClosesWithoutUserAndClosesTheOpenTrip()
    {
        var shift = Start();
        shift.SwitchDirection(Direction.Inbound, InboundRoute, Now.AddMinutes(30));

        var closed = shift.AutoClose(Now.AddMinutes(50), "  Cerrado automáticamente: sin posiciones durante 60 min.  ");

        Assert.True(closed);
        Assert.Equal(ShiftStatus.AutoClosed, shift.Status);
        Assert.Equal(Now.AddMinutes(50), shift.EndedAt);
        Assert.Null(shift.ClosedByUserId);
        Assert.Equal("Cerrado automáticamente: sin posiciones durante 60 min.", shift.CloseNote);
        Assert.All(shift.Trips, trip => Assert.NotNull(trip.EndedAt));
        Assert.Equal(Now.AddMinutes(50), shift.Trips[^1].EndedAt);
        Assert.Null(shift.CurrentTrip);
    }

    [Fact]
    public void AutoClose_BeforeTheStart_EndsAtTheStart()
    {
        var shift = Start();

        Assert.True(shift.AutoClose(Now.AddHours(-2), "Sin señal."));

        Assert.Equal(Now, shift.EndedAt);
        Assert.Equal(Now, shift.Trips[0].EndedAt);
    }

    [Fact]
    public void AutoClose_IsIdempotentAndDoesNotOverrideAnotherClosure()
    {
        var shift = Start();
        shift.End(Now.AddMinutes(10));

        var closed = shift.AutoClose(Now.AddMinutes(20), "Corte diario.");

        Assert.False(closed);
        Assert.Equal((ShiftStatus.Ended, Now.AddMinutes(10), (string?)null), (shift.Status, shift.EndedAt, shift.CloseNote));
        var auto = Start();
        Assert.True(auto.AutoClose(Now.AddMinutes(5), "Corte diario."));
        Assert.False(auto.AutoClose(Now.AddMinutes(6), "Corte diario."));
        Assert.Equal(Now.AddMinutes(5), auto.EndedAt);
    }

    private static Shift Start(Direction direction = Direction.Outbound, Guid? routeId = null) =>
        Shift.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), direction, routeId ?? OutboundRoute, Now);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
