using FluentAssertions;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.UnitTests.Domain;

public class JournalEntryTests
{
    private static readonly Guid Cash = Guid.NewGuid();
    private static readonly Guid Revenue = Guid.NewGuid();
    private static readonly Guid Tax = Guid.NewGuid();

    private static JournalEntry Make(params JournalLineInput[] lines) =>
        JournalEntry.Create(new DateTime(2026, 1, 15, 10, 30, 0), "Test entry", lines);

    [Fact]
    public void Create_BalancedEntry_Succeeds()
    {
        var entry = Make(new JournalLineInput(Cash, 100m, 0), new JournalLineInput(Revenue, 0, 100m));

        entry.Lines.Should().HaveCount(2);
        entry.TotalDebit.Should().Be(100m);
        entry.TotalCredit.Should().Be(100m);
        entry.Source.Should().Be(JournalSource.Manual);
    }

    [Fact]
    public void Create_NormalisesDate_AndGeneratesEntryNumber()
    {
        var entry = Make(new JournalLineInput(Cash, 10m, 0), new JournalLineInput(Revenue, 0, 10m));

        entry.Date.Should().Be(new DateTime(2026, 1, 15));
        entry.EntryNumber.Should().StartWith("JE-20260115-");
    }

    [Fact]
    public void Create_MultiLineEntry_BalancesAcrossLines()
    {
        var entry = Make(
            new JournalLineInput(Cash, 110m, 0),
            new JournalLineInput(Revenue, 0, 100m),
            new JournalLineInput(Tax, 0, 10m));

        entry.TotalDebit.Should().Be(entry.TotalCredit);
    }

    [Theory]
    [InlineData(10000, 9999)]   // one cent short on the credit side
    [InlineData(10000, 10001)]  // one cent over on the credit side
    [InlineData(1, 2)]
    [InlineData(50000, 50)]
    public void Create_UnbalancedEntry_ThrowsWithTotals(int debitCents, int creditCents)
    {
        var debit = debitCents / 100m;
        var credit = creditCents / 100m;

        var act = () => Make(new JournalLineInput(Cash, debit, 0), new JournalLineInput(Revenue, 0, credit));

        act.Should().Throw<UnbalancedJournalEntryException>()
            .Which.Should().Match<UnbalancedJournalEntryException>(e => e.TotalDebit == debit && e.TotalCredit == credit);
    }

    [Fact]
    public void Create_MultiLineUnbalanced_Throws()
    {
        var act = () => Make(
            new JournalLineInput(Cash, 100m, 0),
            new JournalLineInput(Revenue, 0, 60m),
            new JournalLineInput(Tax, 0, 30m));

        act.Should().Throw<UnbalancedJournalEntryException>().WithMessage("*not balanced*");
    }

    [Fact]
    public void Create_SingleLine_Throws()
    {
        var act = () => Make(new JournalLineInput(Cash, 100m, 0));
        act.Should().Throw<DomainException>().WithMessage("*at least two lines*");
    }

    [Fact]
    public void Create_NoLines_Throws()
    {
        var act = () => Make();
        act.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_LineWithDebitAndCredit_Throws()
    {
        var act = () => Make(new JournalLineInput(Cash, 50m, 50m), new JournalLineInput(Revenue, 0, 0.01m));
        act.Should().Throw<DomainException>().WithMessage("*both a debit and a credit*");
    }

    [Fact]
    public void Create_LineWithNoAmount_Throws()
    {
        var act = () => Make(new JournalLineInput(Cash, 0, 0), new JournalLineInput(Revenue, 0, 0));
        act.Should().Throw<DomainException>().WithMessage("*debit or a credit*");
    }

    [Fact]
    public void Create_NegativeAmount_Throws()
    {
        var act = () => Make(new JournalLineInput(Cash, -100m, 0), new JournalLineInput(Revenue, 0, -100m));
        act.Should().Throw<DomainException>().WithMessage("*negative*");
    }

    [Fact]
    public void Create_MoreThanTwoDecimals_Throws()
    {
        var act = () => Make(new JournalLineInput(Cash, 10.005m, 0), new JournalLineInput(Revenue, 0, 10.005m));
        act.Should().Throw<DomainException>().WithMessage("*two decimal places*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankDescription_Throws(string description)
    {
        var act = () => JournalEntry.Create(DateTime.Today, description,
            new[] { new JournalLineInput(Cash, 1m, 0), new JournalLineInput(Revenue, 0, 1m) });
        act.Should().Throw<DomainException>().WithMessage("*description*");
    }

    [Fact]
    public void Create_RecordsSourceAndSourceId()
    {
        var sourceId = Guid.NewGuid();
        var entry = JournalEntry.Create(DateTime.Today, "From bill",
            new[] { new JournalLineInput(Cash, 5m, 0), new JournalLineInput(Revenue, 0, 5m) },
            JournalSource.Bill, sourceId);

        entry.Source.Should().Be(JournalSource.Bill);
        entry.SourceId.Should().Be(sourceId);
    }
}
