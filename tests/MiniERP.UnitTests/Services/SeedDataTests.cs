using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;
using MiniERP.Infrastructure.Security;
using MiniERP.Infrastructure.Seed;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class SeedDataTests : IDisposable
{
    private readonly TestEnv _env = new();
    public void Dispose() => _env.Dispose();

    private async Task SeedAsync()
    {
        await DataSeeder.SeedAsync(_env.Db, new Pbkdf2PasswordHasher(), _env.Today);
        _env.Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Seed_CreatesThreeVendors_ThreeCustomers_AndThreeUsers()
    {
        await SeedAsync();

        _env.Db.Vendors.Count().Should().Be(3);
        _env.Db.Customers.Count().Should().Be(3);
        _env.Db.Users.Select(u => u.Role).ToList().Should().BeEquivalentTo(new[] { UserRole.Admin, UserRole.Accountant, UserRole.Viewer });
    }

    [Fact]
    public async Task Seed_CreatesTwentyTransactions()
    {
        await SeedAsync();

        var transactions = _env.Db.Bills.Count() + _env.Db.Invoices.Count() + _env.Db.Payments.Count()
                           + _env.Db.Receipts.Count() + _env.Db.JournalEntries.Count(e => e.Source == JournalSource.Manual);
        transactions.Should().Be(20);
    }

    [Fact]
    public async Task Seed_ProducesABalancedTrialBalance()
    {
        await SeedAsync();

        var tb = await _env.Journal.GetTrialBalanceAsync(null);

        tb.IsBalanced.Should().BeTrue();
        tb.TotalDebit.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Seed_EveryJournalEntryIsBalanced()
    {
        await SeedAsync();

        var entries = await _env.Db.JournalEntries.Include(e => e.Lines).ToListAsync();
        entries.Should().NotBeEmpty();
        entries.Should().OnlyContain(e => e.TotalDebit == e.TotalCredit);
    }

    [Fact]
    public async Task Seed_SubLedgersReconcileToControlAccounts()
    {
        await SeedAsync();
        var accounts = await _env.Db.Accounts.ToDictionaryAsync(a => a.Code, a => a.Id);

        var ap = await _env.Journal.GetAccountLedgerAsync(accounts["2000"], null, null);
        var ar = await _env.Journal.GetAccountLedgerAsync(accounts["1100"], null, null);
        var apAging = await _env.Payables.GetAgingReportAsync(null);
        var arAging = await _env.Receivables.GetAgingReportAsync(null);

        ap.ClosingBalance.Should().Be(apAging.Totals.Total).And.Be(4990.75m);
        ar.ClosingBalance.Should().Be(arAging.Totals.Total).And.Be(11100.50m);
    }

    [Fact]
    public async Task Seed_AgingReportsSpreadAcrossBuckets()
    {
        await SeedAsync();

        var ar = await _env.Receivables.GetAgingReportAsync(null);

        ar.Totals.Days0To30.Should().BeGreaterThan(0);
        ar.Totals.Days61To90.Should().BeGreaterThan(0);
        ar.Totals.Over90.Should().Be(4100m);
    }

    [Fact]
    public async Task Seed_IsIdempotent()
    {
        await SeedAsync();
        var before = _env.Db.JournalEntries.Count();

        await SeedAsync();

        _env.Db.JournalEntries.Count().Should().Be(before);
        _env.Db.Vendors.Count().Should().Be(3);
    }

    [Fact]
    public async Task Seed_StoresPasswordsOnlyAsHashes()
    {
        await SeedAsync();

        var admin = await _env.Db.Users.SingleAsync(u => u.Username == "admin");
        admin.PasswordHash.Should().StartWith("v1.").And.NotContain(DataSeeder.AdminPassword);
        new Pbkdf2PasswordHasher().Verify(DataSeeder.AdminPassword, admin.PasswordHash).Should().BeTrue();
        new Pbkdf2PasswordHasher().Verify("wrong", admin.PasswordHash).Should().BeFalse();
    }
}
