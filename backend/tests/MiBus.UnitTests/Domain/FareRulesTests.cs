using MiBus.Domain.Common;
using MiBus.Domain.Fares;

namespace MiBus.UnitTests.Domain;

public sealed class FareRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Cercado = Guid.Parse("00000000-0000-0000-0000-0000000a0001");
    private static readonly Guid Quillacollo = Guid.Parse("00000000-0000-0000-0000-0000000a0002");
    private static readonly Guid Sacaba = Guid.Parse("00000000-0000-0000-0000-0000000a0003");

    private static readonly Dictionary<Guid, string> Names = new()
    {
        [Cercado] = "Cochabamba (Cercado)",
        [Quillacollo] = "Quillacollo",
        [Sacaba] = "Sacaba",
    };

    [Theory]
    [InlineData(290, 50, 150)]
    [InlineData(300, 50, 150)]
    [InlineData(450, 50, 230)]
    [InlineData(250, 10, 230)]
    [InlineData(300, 33, 200)]
    [InlineData(100, 95, 10)]
    [InlineData(100, 96, 0)]
    [InlineData(300, 100, 0)]
    [InlineData(10_000, 1, 9900)]
    public void ApplyDiscount_RoundsToTenCentsHalfUp(int general, int percent, int expected)
    {
        Assert.Equal(expected, FareMoney.ApplyDiscount(general, percent));
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(300, 0)]
    [InlineData(300, 101)]
    public void ApplyDiscount_WithoutAGeneralAmountOrOutOfRange_Throws(int general, int percent)
    {
        Assert.Throws<DomainException>(() => FareMoney.ApplyDiscount(general, percent));
    }

    [Fact]
    public void Segment_IsSymmetric_AndNeedsBothZones()
    {
        var forward = FareSegment.Between(Quillacollo, Cercado);
        var backward = FareSegment.Between(Cercado, Quillacollo);

        Assert.Equal(forward, backward);
        Assert.Equal((Cercado, Quillacollo), (forward.OriginZoneId, forward.DestinationZoneId));
        Assert.True(FareSegment.Between(Cercado, Cercado).IsWithinOneZone);
        Assert.Throws<DomainException>(() => FareSegment.Between(Guid.Empty, Cercado));
    }

    [Fact]
    public void Segment_OrdersZonesLikePostgresOrdersUuids()
    {
        var ids = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList();

        foreach (var (a, b) in ids.Zip(ids.Skip(1)))
        {
            var segment = FareSegment.Between(a, b);
            Assert.True(string.CompareOrdinal(segment.OriginZoneId.ToString(), segment.DestinationZoneId.ToString()) <= 0);
        }
    }

    [Fact]
    public void CreateDraft_HasTheThreeCategoriesAsFixedAmountsAndNoRules()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);

        Assert.Equal(FareTableStatus.Draft, table.Status);
        Assert.Equal(
            [PassengerCategory.General, PassengerCategory.Student, PassengerCategory.Senior],
            table.Categories.Select(c => c.Category));
        Assert.All(table.Categories, c => Assert.Equal((FareCalculation.FixedAmount, (int?)null), (c.Calculation, c.DiscountPercent)));
        Assert.Empty(table.Rules);
        Assert.Throws<DomainException>(() => FareTable.CreateDraft(Guid.Empty, 1));
        Assert.Throws<DomainException>(() => FareTable.CreateDraft(Guid.NewGuid(), 0));
    }

    [Fact]
    public void Replace_TheSameSegmentInBothDirections_IsADuplicate()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);

        var error = Assert.Throws<DomainException>(() => table.Replace(null, [], [
            Amount(Cercado, Quillacollo, PassengerCategory.General, 400),
            Amount(Quillacollo, Cercado, PassengerCategory.General, 450),
        ]));

        Assert.Contains("repetido", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-300)]
    [InlineData(FareTable.MaxAmountCents + 1)]
    public void Replace_AmountsMustBePositiveAndReasonable(int amount)
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);

        Assert.Throws<DomainException>(() => table.Replace(null, [], [Amount(Cercado, Cercado, PassengerCategory.General, amount)]));
    }

    [Fact]
    public void Replace_InvalidCategorySettings_Throw()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);

        Assert.Throws<DomainException>(() => table.Replace(null, [new(PassengerCategory.General, FareCalculation.DiscountPercent, 10)], []));
        Assert.Throws<DomainException>(() => table.Replace(null, [new(PassengerCategory.Student, FareCalculation.FixedAmount, 10)], []));
        Assert.Throws<DomainException>(() => table.Replace(null, [new(PassengerCategory.Student, FareCalculation.DiscountPercent, 0)], []));
        Assert.Throws<DomainException>(() => table.Replace(null, [new(PassengerCategory.Student, FareCalculation.DiscountPercent, 101)], []));
        Assert.Throws<DomainException>(() => table.Replace(
            null,
            [new(PassengerCategory.Senior, FareCalculation.FixedAmount), new(PassengerCategory.Senior, FareCalculation.FixedAmount)],
            []));
        Assert.Throws<DomainException>(() => table.Replace(
            null,
            [new(PassengerCategory.Student, FareCalculation.DiscountPercent, 50)],
            [Amount(Cercado, Cercado, PassengerCategory.Student, 150)]));
    }

    [Fact]
    public void Replace_KeepsUnchangedRules_UpdatesAmounts_AndRemovesMissingOnes()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);
        table.Replace(null, [], [
            Amount(Cercado, Cercado, PassengerCategory.General, 300),
            Amount(Cercado, Quillacollo, PassengerCategory.General, 400),
        ]);
        var kept = table.Rules.Single(r => r.Segment.IsWithinOneZone);

        table.Replace(Now.AddDays(1), [], [
            Amount(Cercado, Cercado, PassengerCategory.General, 350),
            Amount(Quillacollo, Quillacollo, PassengerCategory.General, 200),
        ]);

        Assert.Same(kept, table.Rules.Single(r => r.Segment == FareSegment.Between(Cercado, Cercado)));
        Assert.Equal(350, kept.AmountCents);
        Assert.Equal(2, table.Rules.Count);
        Assert.DoesNotContain(table.Rules, r => r.Segment == FareSegment.Between(Cercado, Quillacollo));
        Assert.Equal(Now.AddDays(1), table.EffectiveFrom);
    }

    [Fact]
    public void Prepare_WithoutSegments_Throws()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);

        Assert.Throws<DomainException>(() => table.PrepareForPublication(Names, Now));
    }

    [Fact]
    public void Prepare_ASegmentWithoutGeneral_IsAnIncompleteMatrix()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);
        table.Replace(null, [], [
            Amount(Cercado, Cercado, PassengerCategory.General, 300),
            Amount(Cercado, Quillacollo, PassengerCategory.Student, 200),
        ]);

        var error = Assert.Throws<DomainException>(() => table.PrepareForPublication(Names, Now));

        Assert.Contains("«Cochabamba (Cercado)» ↔ «Quillacollo» no tiene tarifa general", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Prepare_AGeneralStillPending_Throws()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);
        table.Replace(null, [], [Amount(Cercado, Cercado, PassengerCategory.General, null)]);

        Assert.Throws<DomainException>(() => table.PrepareForPublication(Names, Now));
    }

    [Fact]
    public void Prepare_ADiscountWithoutPercent_Throws()
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);
        table.Replace(null, [new(PassengerCategory.Student, FareCalculation.DiscountPercent)], [Amount(Cercado, Cercado, PassengerCategory.General, 300)]);

        var error = Assert.Throws<DomainException>(() => table.PrepareForPublication(Names, Now));

        Assert.Contains("Estudiante", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Prepare_RetroactiveOrTooDistantValidity_OrAnArchivedZone_Throws()
    {
        var past = Draft(Now.AddMinutes(-1));
        var distant = Draft(Now.AddDays(FareTable.MaxScheduleDays + 1));
        var archivedZone = Draft(null);

        Assert.Throws<DomainException>(() => past.PrepareForPublication(Names, Now));
        Assert.Throws<DomainException>(() => distant.PrepareForPublication(Names, Now));
        Assert.Throws<DomainException>(() => archivedZone.PrepareForPublication(new Dictionary<Guid, string> { [Cercado] = "Cercado" }, Now));
    }

    [Fact]
    public void Prepare_CompletesTheMatrix_ComputesDiscounts_AndCopiesZoneNames()
    {
        var table = Draft(null);

        table.PrepareForPublication(Names, Now);

        Assert.Equal(Now, table.EffectiveFrom);
        Assert.Equal(6, table.Rules.Count);
        Assert.All(table.Rules, r => Assert.NotNull(r.OriginZoneName));
        var within = table.Rules.Where(r => r.Segment.IsWithinOneZone).ToDictionary(r => r.Category, r => r.AmountCents);
        var between = table.Rules.Where(r => !r.Segment.IsWithinOneZone).ToDictionary(r => r.Category, r => r.AmountCents);
        Assert.Equal(new int?[] { 300, 150, null }, [within[PassengerCategory.General], within[PassengerCategory.Student], within[PassengerCategory.Senior]]);
        Assert.Equal(new int?[] { 450, 230, 400 }, [between[PassengerCategory.General], between[PassengerCategory.Student], between[PassengerCategory.Senior]]);
        Assert.Equal(
            ("Cochabamba (Cercado)", "Quillacollo"),
            table.Rules.Where(r => !r.Segment.IsWithinOneZone).Select(r => (r.OriginZoneName, r.DestinationZoneName)).Distinct().Single());
    }

    [Fact]
    public void Publish_RequiresPreparation_ThenTheTableIsImmutable()
    {
        var table = Draft(null);
        var publisher = Guid.NewGuid();

        Assert.Throws<DomainException>(() => table.Publish(publisher, Now));
        table.PrepareForPublication(Names, Now);
        Assert.Throws<DomainException>(() => table.Publish(Guid.Empty, Now));
        table.Publish(publisher, Now);

        Assert.Equal((FareTableStatus.Published, (Guid?)publisher, (DateTimeOffset?)Now), (table.Status, table.PublishedBy, table.PublishedAt));
        Assert.Throws<DomainException>(() => table.Replace(null, [], []));
        Assert.Throws<DomainException>(() => table.PrepareForPublication(Names, Now));
        Assert.Throws<DomainException>(() => table.Publish(publisher, Now));
    }

    [Fact]
    public void Archive_OnlyRetiresAScheduledTable()
    {
        var current = Published(null);
        var scheduled = Published(Now.AddDays(3));

        Assert.Throws<DomainException>(() => current.Archive(Now));
        Assert.Throws<DomainException>(() => Draft(null).Archive(Now));
        scheduled.Archive(Now);

        Assert.Equal(FareTableStatus.Archived, scheduled.Status);
        Assert.Throws<DomainException>(() => scheduled.Archive(Now));
    }

    [Fact]
    public void CopyAsDraft_CopiesSettingsAndFixedAmounts_ButNotComputedDiscountsNamesOrValidity()
    {
        var source = Published(Now.AddDays(3));

        var copy = source.CopyAsDraft(source.LineId, 2);

        Assert.Equal((FareTableStatus.Draft, 2, (DateTimeOffset?)null), (copy.Status, copy.Version, copy.EffectiveFrom));
        Assert.Equal(
            (FareCalculation.DiscountPercent, (int?)50),
            (copy.CategoryOf(PassengerCategory.Student).Calculation, copy.CategoryOf(PassengerCategory.Student).DiscountPercent));
        Assert.DoesNotContain(copy.Rules, r => r.Category == PassengerCategory.Student);
        Assert.All(copy.Rules, r => Assert.Null(r.OriginZoneName));
        Assert.Equal(400, copy.Rules.Single(r => r.Category == PassengerCategory.Senior && r.AmountCents is not null).AmountCents);
        Assert.NotEqual(source.Rules.Select(r => r.Id).Order(), copy.Rules.Select(r => r.Id).Order());
    }

    [Fact]
    public void Schedule_ClassifiesCurrentScheduledAndSupersededVersions_WithTheirEnd()
    {
        var line = Guid.NewGuid();
        var other = Guid.NewGuid();
        var v1 = new PublishedFare(Guid.NewGuid(), line, 1, Now.AddDays(-60));
        var v2 = new PublishedFare(Guid.NewGuid(), line, 2, Now.AddDays(-10));
        var v3 = new PublishedFare(Guid.NewGuid(), line, 3, Now.AddDays(5));
        var onlyFuture = new PublishedFare(Guid.NewGuid(), other, 1, Now.AddHours(1));

        var schedule = FareSchedule.Of([v3, v1, onlyFuture, v2], Now);

        Assert.Equal(new FareValidity(FareTableState.Superseded, v2.EffectiveFrom), schedule.ValidityOf(v1.Id, FareTableStatus.Published));
        Assert.Equal(new FareValidity(FareTableState.Current, v3.EffectiveFrom), schedule.ValidityOf(v2.Id, FareTableStatus.Published));
        Assert.Equal(new FareValidity(FareTableState.Scheduled, null), schedule.ValidityOf(v3.Id, FareTableStatus.Published));
        Assert.Equal(v2, schedule.CurrentOf(line));
        Assert.Equal(v3, schedule.ScheduledOf(line));
        Assert.Null(schedule.CurrentOf(other));
        Assert.Equal(onlyFuture, schedule.ScheduledOf(other));
        Assert.True(schedule.IsInForceOrScheduled(v2.Id) && schedule.IsInForceOrScheduled(v3.Id));
        Assert.False(schedule.IsInForceOrScheduled(v1.Id));
        Assert.Equal(FareTableState.Draft, schedule.ValidityOf(Guid.NewGuid(), FareTableStatus.Draft).State);
        Assert.Equal(FareTableState.Archived, schedule.ValidityOf(Guid.NewGuid(), FareTableStatus.Archived).State);
    }

    [Fact]
    public void Schedule_WhenTheScheduledTimeArrives_TheScheduledBecomesCurrent()
    {
        var line = Guid.NewGuid();
        var current = new PublishedFare(Guid.NewGuid(), line, 1, Now.AddDays(-1));
        var next = new PublishedFare(Guid.NewGuid(), line, 2, Now.AddDays(2));

        var later = FareSchedule.Of([current, next], Now.AddDays(2));

        Assert.Equal(next, later.CurrentOf(line));
        Assert.Null(later.ScheduledOf(line));
        Assert.Equal(FareTableState.Superseded, later.ValidityOf(current.Id, FareTableStatus.Published).State);
    }

    [Fact]
    public void Schedule_AVersionStartingExactlyNow_IsCurrentNotScheduled()
    {
        var line = Guid.NewGuid();
        var previous = new PublishedFare(Guid.NewGuid(), line, 1, Now.AddDays(-1));
        var startingNow = new PublishedFare(Guid.NewGuid(), line, 2, Now);

        var schedule = FareSchedule.Of([previous, startingNow], Now);

        Assert.Equal(startingNow, schedule.CurrentOf(line));
        Assert.Null(schedule.ScheduledOf(line));
        Assert.Equal(new FareValidity(FareTableState.Superseded, Now), schedule.ValidityOf(previous.Id, FareTableStatus.Published));
    }

    [Fact]
    public void Replace_AndPublish_StoreDatesInUtc()
    {
        var table = Draft(new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.FromHours(-4)));

        table.PrepareForPublication(Names, Now);
        table.Publish(Guid.NewGuid(), Now.ToOffset(TimeSpan.FromHours(-4)));

        Assert.Equal((TimeSpan.Zero, new DateTimeOffset(2026, 12, 10, 4, 0, 0, TimeSpan.Zero)), (table.EffectiveFrom!.Value.Offset, table.EffectiveFrom.Value));
        Assert.Equal(TimeSpan.Zero, table.PublishedAt!.Value.Offset);
    }

    private static FareAmount Amount(Guid from, Guid to, PassengerCategory category, int? cents) =>
        new(FareSegment.Between(from, to), category, cents);

    private static FareTable Draft(DateTimeOffset? effectiveFrom)
    {
        var table = FareTable.CreateDraft(Guid.NewGuid(), 1);
        table.Replace(
            effectiveFrom,
            [new(PassengerCategory.Student, FareCalculation.DiscountPercent, 50)],
            [
                Amount(Cercado, Cercado, PassengerCategory.General, 300),
                Amount(Quillacollo, Cercado, PassengerCategory.General, 450),
                Amount(Cercado, Quillacollo, PassengerCategory.Senior, 400),
            ]);
        return table;
    }

    private static FareTable Published(DateTimeOffset? effectiveFrom)
    {
        var table = Draft(effectiveFrom);
        table.PrepareForPublication(Names, Now);
        table.Publish(Guid.NewGuid(), Now);
        return table;
    }
}
