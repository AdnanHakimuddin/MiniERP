using FluentAssertions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class JournalServiceTests : IDisposable
{
    private readonly TestEnv _env = new();
    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task Create_BalancedEntry_IsPersistedWithLines()
    {
        var a = await _env.SeedChartAsync();

        var dto = await _env.PostAsync(new DateTime(2026, 6, 1), "Owner investment",
            (a["1000"], 5000m, 0), (a["3000"], 0, 5000m));

        dto.TotalDebit.Should().Be(5000m);
        dto.TotalCredit.Should().Be(5000m);
        dto.Lines.Should().HaveCount(2);
        dto.Lines.Single(l => l.Debit > 0).AccountCode.Should().Be("1000");
        (await _env.Journal.GetAsync(dto.Id)).EntryNumber.Should().Be(dto.EntryNumber);
    }

    [Fact]
    public async Task Create_UnbalancedEntry_IsRejected_AndNothingIsSaved()
    {
        var a = await _env.SeedChartAsync();

        var act = () => _env.PostAsync(new DateTime(2026, 6, 1), "Bad entry",
            (a["1000"], 100m, 0), (a["3000"], 0, 99.99m));

        await act.Should().ThrowAsync<UnbalancedJournalEntryException>();
        _env.Db.ChangeTracker.Clear();
        _env.Db.JournalEntries.Count().Should().Be(0);
        _env.Db.JournalLines.Count().Should().Be(0);
    }

    [Fact]
    public async Task Create_UnknownAccount_ThrowsNotFound()
    {
        var a = await _env.SeedChartAsync();

        var act = () => _env.PostAsync(new DateTime(2026, 6, 1), "Unknown",
            (a["1000"], 10m, 0), (Guid.NewGuid(), 0, 10m));

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Create_InactiveAccount_ThrowsDomainException()
    {
        var a = await _env.SeedChartAsync();
        await _env.Accounts.UpdateAsync(a["5100"], new UpdateAccountRequest { Name = "Rent", IsActive = false });

        var act = () => _env.PostAsync(new DateTime(2026, 6, 1), "Rent",
            (a["5100"], 10m, 0), (a["1000"], 0, 10m));

        await act.Should().ThrowAsync<DomainException>().WithMessage("*inactive*");
    }

    [Fact]
    public async Task AccountLedger_DebitNormalAccount_ComputesRunningBalance()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Capital", (a["1000"], 1000m, 0), (a["3000"], 0, 1000m));
        await _env.PostAsync(new DateTime(2026, 6, 5), "Sale", (a["1000"], 500m, 0), (a["4000"], 0, 500m));
        await _env.PostAsync(new DateTime(2026, 6, 9), "Rent", (a["5100"], 300m, 0), (a["1000"], 0, 300m));

        var ledger = await _env.Journal.GetAccountLedgerAsync(a["1000"], null, null);

        ledger.Lines.Select(l => l.RunningBalance).Should().Equal(1000m, 1500m, 1200m);
        ledger.ClosingBalance.Should().Be(1200m);
        ledger.OpeningBalance.Should().Be(0);
    }

    [Fact]
    public async Task AccountLedger_CreditNormalAccount_RunsInCreditDirection()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Sale 1", (a["1000"], 400m, 0), (a["4000"], 0, 400m));
        await _env.PostAsync(new DateTime(2026, 6, 2), "Sale 2", (a["1000"], 100m, 0), (a["4000"], 0, 100m));
        await _env.PostAsync(new DateTime(2026, 6, 3), "Refund", (a["4000"], 50m, 0), (a["1000"], 0, 50m));

        var ledger = await _env.Journal.GetAccountLedgerAsync(a["4000"], null, null);

        ledger.Lines.Select(l => l.RunningBalance).Should().Equal(400m, 500m, 450m);
    }

    [Fact]
    public async Task AccountLedger_WithFromDate_ReportsOpeningBalanceAndOnlyLaterLines()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 5, 1), "Old", (a["1000"], 1000m, 0), (a["3000"], 0, 1000m));
        await _env.PostAsync(new DateTime(2026, 6, 10), "New", (a["1000"], 200m, 0), (a["4000"], 0, 200m));

        var ledger = await _env.Journal.GetAccountLedgerAsync(a["1000"], new DateTime(2026, 6, 1), null);

        ledger.OpeningBalance.Should().Be(1000m);
        ledger.Lines.Should().ContainSingle().Which.RunningBalance.Should().Be(1200m);
    }

    [Fact]
    public async Task AccountLedger_UnknownAccount_ThrowsNotFound()
    {
        var act = () => _env.Journal.GetAccountLedgerAsync(Guid.NewGuid(), null, null);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task TrialBalance_AfterSeveralEntries_DebitsEqualCredits()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Capital", (a["1000"], 10000m, 0), (a["3000"], 0, 10000m));
        await _env.PostAsync(new DateTime(2026, 6, 2), "Sale", (a["1100"], 2500.50m, 0), (a["4000"], 0, 2500.50m));
        await _env.PostAsync(new DateTime(2026, 6, 3), "Rent", (a["5100"], 1200m, 0), (a["1000"], 0, 1200m));

        var tb = await _env.Journal.GetTrialBalanceAsync(null);

        tb.IsBalanced.Should().BeTrue();
        tb.TotalDebit.Should().Be(tb.TotalCredit).And.Be(12500.50m);
        tb.Lines.Single(l => l.AccountCode == "1000").Debit.Should().Be(8800m);
        tb.Lines.Single(l => l.AccountCode == "3000").Credit.Should().Be(10000m);
    }

    [Fact]
    public async Task TrialBalance_AsOfDate_ExcludesLaterEntries()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Early", (a["1000"], 100m, 0), (a["3000"], 0, 100m));
        await _env.PostAsync(new DateTime(2026, 6, 20), "Late", (a["1000"], 900m, 0), (a["3000"], 0, 900m));

        var tb = await _env.Journal.GetTrialBalanceAsync(new DateTime(2026, 6, 10));

        tb.TotalDebit.Should().Be(100m);
        tb.IsBalanced.Should().BeTrue();
        tb.AsOf.Should().Be(new DateTime(2026, 6, 10));
    }

    [Fact]
    public async Task TrialBalance_Empty_IsBalancedWithNoLines()
    {
        var tb = await _env.Journal.GetTrialBalanceAsync(null);
        tb.Lines.Should().BeEmpty();
        tb.IsBalanced.Should().BeTrue();
    }

    [Fact]
    public async Task TrialBalanceV2_GroupsByAccountType_AndReportsZeroDifference()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 6, 1), "Capital", (a["1000"], 1000m, 0), (a["3000"], 0, 1000m));
        await _env.PostAsync(new DateTime(2026, 6, 2), "Rent", (a["5100"], 200m, 0), (a["1000"], 0, 200m));

        var tb = await _env.Journal.GetTrialBalanceV2Async(null);

        tb.Groups.Select(g => g.AccountType).Should().Equal(AccountType.Asset, AccountType.Equity, AccountType.Expense);
        tb.AccountCount.Should().Be(3);
        tb.Difference.Should().Be(0);
        tb.IsBalanced.Should().BeTrue();
        tb.Groups.Single(g => g.AccountType == AccountType.Asset).TotalDebit.Should().Be(800m);
    }

    [Fact]
    public async Task List_FiltersByAccount_AndPaginates()
    {
        var a = await _env.SeedChartAsync();
        for (var i = 1; i <= 5; i++)
            await _env.PostAsync(new DateTime(2026, 6, i), $"Sale {i}", (a["1000"], 10m * i, 0), (a["4000"], 0, 10m * i));
        await _env.PostAsync(new DateTime(2026, 6, 9), "Rent", (a["5100"], 5m, 0), (a["3000"], 0, 5m));

        var page = await _env.Journal.ListAsync(new JournalEntryQuery { AccountId = a["4000"], PageSize = 2, Page = 2, SortBy = "Date" });

        page.TotalCount.Should().Be(5);
        page.TotalPages.Should().Be(3);
        page.Items.Should().HaveCount(2);
        page.Items.Select(e => e.Description).Should().Equal("Sale 3", "Sale 4");
    }

    [Fact]
    public async Task List_FiltersByDateRange()
    {
        var a = await _env.SeedChartAsync();
        await _env.PostAsync(new DateTime(2026, 1, 1), "Jan", (a["1000"], 1m, 0), (a["3000"], 0, 1m));
        await _env.PostAsync(new DateTime(2026, 3, 1), "Mar", (a["1000"], 1m, 0), (a["3000"], 0, 1m));
        await _env.PostAsync(new DateTime(2026, 5, 1), "May", (a["1000"], 1m, 0), (a["3000"], 0, 1m));

        var page = await _env.Journal.ListAsync(new JournalEntryQuery { From = new DateTime(2026, 2, 1), To = new DateTime(2026, 4, 1) });

        page.Items.Should().ContainSingle().Which.Description.Should().Be("Mar");
    }
}
