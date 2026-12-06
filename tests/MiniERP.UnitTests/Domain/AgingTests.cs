using FluentAssertions;
using MiniERP.Application.Reports;
using MiniERP.Domain.Accounting;
using MiniERP.Domain.Enums;

namespace MiniERP.UnitTests.Domain;

public class AgingTests
{
    private static readonly DateTime AsOf = new(2026, 6, 30);
    private static readonly Guid PartyA = Guid.NewGuid();
    private static readonly Guid PartyB = Guid.NewGuid();

    [Theory]
    [InlineData(-10, AgingBucket.Days0To30)]   // not yet due
    [InlineData(0, AgingBucket.Days0To30)]     // due today
    [InlineData(1, AgingBucket.Days0To30)]
    [InlineData(30, AgingBucket.Days0To30)]    // upper edge
    [InlineData(31, AgingBucket.Days31To60)]   // lower edge
    [InlineData(60, AgingBucket.Days31To60)]
    [InlineData(61, AgingBucket.Days61To90)]
    [InlineData(90, AgingBucket.Days61To90)]
    [InlineData(91, AgingBucket.Over90)]
    [InlineData(365, AgingBucket.Over90)]
    public void GetBucket_UsesDaysPastDue(int daysPastDue, AgingBucket expected) =>
        AgingCalculator.GetBucket(AsOf.AddDays(-daysPastDue), AsOf).Should().Be(expected);

    [Fact]
    public void GetBucket_IgnoresTimeOfDay() =>
        AgingCalculator.GetBucket(AsOf.AddDays(-30).AddHours(23), AsOf.AddHours(1)).Should().Be(AgingBucket.Days0To30);

    [Fact]
    public void Build_PlacesEachItemInTheRightBucket()
    {
        var report = AgingReportBuilder.Build(new[]
        {
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-10), 100m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-45), 200m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-75), 300m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-120), 400m),
        }, AsOf);

        var row = report.Rows.Should().ContainSingle().Subject;
        row.Days0To30.Should().Be(100m);
        row.Days31To60.Should().Be(200m);
        row.Days61To90.Should().Be(300m);
        row.Over90.Should().Be(400m);
        row.Total.Should().Be(1000m);
    }

    [Fact]
    public void Build_SumsItemsInTheSameBucket()
    {
        var report = AgingReportBuilder.Build(new[]
        {
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-5), 100m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-20), 50.25m),
        }, AsOf);

        report.Rows.Single().Days0To30.Should().Be(150.25m);
    }

    [Fact]
    public void Build_NotYetDueItems_AreInTheFirstBucket()
    {
        var report = AgingReportBuilder.Build(new[] { new AgingItem(PartyA, "Alpha", AsOf.AddDays(20), 80m) }, AsOf);
        report.Rows.Single().Days0To30.Should().Be(80m);
    }

    [Fact]
    public void Build_GroupsByParty_AndOrdersByName()
    {
        var report = AgingReportBuilder.Build(new[]
        {
            new AgingItem(PartyB, "Zulu", AsOf.AddDays(-10), 10m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-10), 20m),
        }, AsOf);

        report.Rows.Select(r => r.PartyName).Should().Equal("Alpha", "Zulu");
    }

    [Fact]
    public void Build_TotalsRow_SumsEveryBucket()
    {
        var report = AgingReportBuilder.Build(new[]
        {
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-10), 100m),
            new AgingItem(PartyB, "Zulu", AsOf.AddDays(-10), 25m),
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-50), 200m),
            new AgingItem(PartyB, "Zulu", AsOf.AddDays(-70), 300m),
            new AgingItem(PartyB, "Zulu", AsOf.AddDays(-200), 400m),
        }, AsOf);

        report.Totals.Days0To30.Should().Be(125m);
        report.Totals.Days31To60.Should().Be(200m);
        report.Totals.Days61To90.Should().Be(300m);
        report.Totals.Over90.Should().Be(400m);
        report.Totals.Total.Should().Be(1025m);
    }

    [Fact]
    public void Build_ExcludesItemsWithNothingOutstanding()
    {
        var report = AgingReportBuilder.Build(new[]
        {
            new AgingItem(PartyA, "Alpha", AsOf.AddDays(-100), 0m),
            new AgingItem(PartyB, "Zulu", AsOf.AddDays(-5), 10m),
        }, AsOf);

        report.Rows.Should().ContainSingle(r => r.PartyName == "Zulu");
    }

    [Fact]
    public void Build_NoItems_ReturnsEmptyReportWithZeroTotals()
    {
        var report = AgingReportBuilder.Build(Array.Empty<AgingItem>(), AsOf);

        report.Rows.Should().BeEmpty();
        report.Totals.Total.Should().Be(0);
        report.AsOf.Should().Be(AsOf);
    }

    [Fact]
    public void Build_ChangingTheAsOfDate_MovesItemsToOlderBuckets()
    {
        var items = new[] { new AgingItem(PartyA, "Alpha", AsOf, 100m) };

        AgingReportBuilder.Build(items, AsOf).Rows.Single().Days0To30.Should().Be(100m);
        AgingReportBuilder.Build(items, AsOf.AddDays(45)).Rows.Single().Days31To60.Should().Be(100m);
        AgingReportBuilder.Build(items, AsOf.AddDays(120)).Rows.Single().Over90.Should().Be(100m);
    }
}
