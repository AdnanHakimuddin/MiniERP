using FluentAssertions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class PayablesServiceTests : IDisposable
{
    private readonly TestEnv _env = new();
    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task CreateBill_StartsAsDraft_WithoutAnyJournalEntry()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();

        var bill = await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "B-1", Amount = 500m, IssueDate = _env.Today, DueDate = _env.Today.AddDays(30)
        });

        bill.Status.Should().Be(DocumentStatus.Draft);
        bill.JournalEntryId.Should().BeNull();
        _env.Db.JournalEntries.Count().Should().Be(0);
    }

    [Fact]
    public async Task CreateBill_DuplicateNumberForSameVendor_ThrowsConflict()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var request = new CreateBillRequest { VendorId = vendor.Id, Number = "B-1", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today };
        await _env.Payables.CreateBillAsync(request);

        var act = () => _env.Payables.CreateBillAsync(request);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task CreateBill_ExpenseAccountOfWrongType_Throws()
    {
        var a = await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();

        var act = () => _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "B-1", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today,
            ExpenseAccountId = a["4000"]
        });

        await act.Should().ThrowAsync<DomainException>().WithMessage("*Expense*");
    }

    [Fact]
    public async Task CreateBill_UnknownVendor_ThrowsNotFound()
    {
        var act = () => _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = Guid.NewGuid(), Number = "B-1", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today
        });
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task ApproveBill_PostsBalancedEntry_DebitExpense_CreditPayables()
    {
        var a = await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();

        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 1250m, 30);

        bill.Status.Should().Be(DocumentStatus.Approved);
        bill.JournalEntryId.Should().NotBeNull();
        var entry = await _env.Journal.GetAsync(bill.JournalEntryId!.Value);
        entry.Source.Should().Be(JournalSource.Bill);
        entry.SourceId.Should().Be(bill.Id);
        entry.TotalDebit.Should().Be(entry.TotalCredit).And.Be(1250m);
        entry.Lines.Single(l => l.Debit > 0).AccountId.Should().Be(a["5000"]);
        entry.Lines.Single(l => l.Credit > 0).AccountId.Should().Be(a["2000"]);
    }

    [Fact]
    public async Task ApproveBill_UsesTheBillsOwnExpenseAccount()
    {
        var a = await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var created = await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "RENT-1", Amount = 900m, IssueDate = _env.Today, DueDate = _env.Today.AddDays(10),
            ExpenseAccountId = a["5100"]
        });

        var bill = await _env.Payables.ApproveBillAsync(created.Id);

        var entry = await _env.Journal.GetAsync(bill.JournalEntryId!.Value);
        entry.Lines.Single(l => l.Debit > 0).AccountCode.Should().Be("5100");
    }

    [Fact]
    public async Task ApproveBill_Twice_ThrowsAndPostsOnlyOneEntry()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, 30);

        var act = () => _env.Payables.ApproveBillAsync(bill.Id);

        await act.Should().ThrowAsync<DomainException>();
        _env.Db.ChangeTracker.Clear();
        _env.Db.JournalEntries.Count().Should().Be(1);
    }

    [Fact]
    public async Task ApproveBill_WhenPayablesAccountMissing_ThrowsAndPostsNothing()
    {
        var vendor = await _env.AddVendorAsync();
        var created = await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "B-1", Amount = 100m, IssueDate = _env.Today, DueDate = _env.Today
        });

        var act = () => _env.Payables.ApproveBillAsync(created.Id);

        await act.Should().ThrowAsync<DomainException>().WithMessage("*missing or inactive*");
        _env.Db.ChangeTracker.Clear();
        _env.Db.JournalEntries.Count().Should().Be(0);
    }

    [Fact]
    public async Task PayBill_Partial_PostsDebitPayablesCreditCash_AndKeepsBillApproved()
    {
        var a = await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 1000m, 30);

        var payment = await _env.Payables.PayBillAsync(bill.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 400m, Reference = "TRF-1" });

        var entry = await _env.Journal.GetAsync(payment.JournalEntryId!.Value);
        entry.Source.Should().Be(JournalSource.BillPayment);
        entry.Lines.Single(l => l.Debit > 0).AccountId.Should().Be(a["2000"]);
        entry.Lines.Single(l => l.Credit > 0).AccountId.Should().Be(a["1000"]);

        var reloaded = await _env.Payables.GetBillAsync(bill.Id);
        reloaded.Status.Should().Be(DocumentStatus.Approved);
        reloaded.Outstanding.Should().Be(600m);
        (await _env.Payables.ListPaymentsAsync(bill.Id)).Should().ContainSingle();
    }

    [Fact]
    public async Task PayBill_InFull_MarksPaid()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 1000m, -5);

        await _env.Payables.PayBillAsync(bill.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 1000m });

        (await _env.Payables.GetBillAsync(bill.Id)).Status.Should().Be(DocumentStatus.Paid);
    }

    [Fact]
    public async Task PayBill_MoreThanOutstanding_ThrowsAndPostsNothing()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, 30);

        var act = () => _env.Payables.PayBillAsync(bill.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 100.01m });

        await act.Should().ThrowAsync<DomainException>();
        _env.Db.ChangeTracker.Clear();
        _env.Db.Payments.Count().Should().Be(0);
        _env.Db.JournalEntries.Count().Should().Be(1); // only the approval entry
    }

    [Fact]
    public async Task PayBill_OnDraftBill_Throws()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var draft = await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "B-1", Amount = 100m, IssueDate = _env.Today, DueDate = _env.Today
        });

        var act = () => _env.Payables.PayBillAsync(draft.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 10m });

        await act.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task Bill_ApprovedAndPastDue_IsReportedAsOverdue()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, -3);

        bill.Status.Should().Be(DocumentStatus.Overdue);
    }

    [Fact]
    public async Task ListBills_StatusFilter_SeparatesOverdueFromApproved()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        await _env.ApprovedBillAsync(vendor.Id, "OLD", 100m, -10);
        await _env.ApprovedBillAsync(vendor.Id, "NEW", 100m, 10);
        await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "DRAFT", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today.AddDays(5)
        });

        var overdue = await _env.Payables.ListBillsAsync(new DocumentQuery { Status = DocumentStatus.Overdue });
        var approved = await _env.Payables.ListBillsAsync(new DocumentQuery { Status = DocumentStatus.Approved });
        var draft = await _env.Payables.ListBillsAsync(new DocumentQuery { Status = DocumentStatus.Draft });

        overdue.Items.Select(b => b.Number).Should().Equal("OLD");
        approved.Items.Select(b => b.Number).Should().Equal("NEW");
        draft.Items.Select(b => b.Number).Should().Equal("DRAFT");
    }

    // ---------- Aging ----------

    [Fact]
    public async Task Aging_PlacesOutstandingAmountsInTheCorrectBuckets()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync("Alpha Supplies");
        await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, 10);    // not yet due  -> 0-30
        await _env.ApprovedBillAsync(vendor.Id, "B-2", 200m, -30);   // 30 days past -> 0-30
        await _env.ApprovedBillAsync(vendor.Id, "B-3", 300m, -31);   // 31 days past -> 31-60
        await _env.ApprovedBillAsync(vendor.Id, "B-4", 400m, -61);   // 61 days past -> 61-90
        await _env.ApprovedBillAsync(vendor.Id, "B-5", 500m, -91);   // 91 days past -> 90+

        var report = await _env.Payables.GetAgingReportAsync(null);

        var row = report.Rows.Should().ContainSingle().Subject;
        row.PartyName.Should().Be("Alpha Supplies");
        row.Days0To30.Should().Be(300m);
        row.Days31To60.Should().Be(300m);
        row.Days61To90.Should().Be(400m);
        row.Over90.Should().Be(500m);
        report.Totals.Total.Should().Be(1500m);
    }

    [Fact]
    public async Task Aging_UsesOutstandingAmount_AfterPartialPayment()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var bill = await _env.ApprovedBillAsync(vendor.Id, "B-1", 1000m, -45);
        await _env.Payables.PayBillAsync(bill.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 250m });

        var report = await _env.Payables.GetAgingReportAsync(null);

        report.Totals.Days31To60.Should().Be(750m);
    }

    [Fact]
    public async Task Aging_ExcludesDraftAndPaidBills()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        await _env.Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendor.Id, Number = "DRAFT", Amount = 100m, IssueDate = _env.Today.AddDays(-90), DueDate = _env.Today.AddDays(-60)
        });
        var paid = await _env.ApprovedBillAsync(vendor.Id, "PAID", 100m, -60);
        await _env.Payables.PayBillAsync(paid.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 100m });

        var report = await _env.Payables.GetAgingReportAsync(null);

        report.Rows.Should().BeEmpty();
    }

    [Fact]
    public async Task Aging_WithExplicitAsOfDate_ShiftsBuckets()
    {
        await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        await _env.ApprovedBillAsync(vendor.Id, "B-1", 100m, 0);

        var later = await _env.Payables.GetAgingReportAsync(_env.Today.AddDays(100));

        later.Totals.Over90.Should().Be(100m);
        later.AsOf.Should().Be(_env.Today.AddDays(100));
    }

    [Fact]
    public async Task Aging_SeparatesVendors()
    {
        await _env.SeedChartAsync();
        var v1 = await _env.AddVendorAsync("Alpha");
        var v2 = await _env.AddVendorAsync("Beta");
        await _env.ApprovedBillAsync(v1.Id, "A-1", 100m, -40);
        await _env.ApprovedBillAsync(v2.Id, "B-1", 200m, -100);

        var report = await _env.Payables.GetAgingReportAsync(null);

        report.Rows.Select(r => r.PartyName).Should().Equal("Alpha", "Beta");
        report.Rows[0].Days31To60.Should().Be(100m);
        report.Rows[1].Over90.Should().Be(200m);
    }

    [Fact]
    public async Task Payables_ControlAccountMatchesAgingTotal()
    {
        var a = await _env.SeedChartAsync();
        var vendor = await _env.AddVendorAsync();
        var b1 = await _env.ApprovedBillAsync(vendor.Id, "B-1", 1000m, -20);
        await _env.ApprovedBillAsync(vendor.Id, "B-2", 700m, 5);
        await _env.Payables.PayBillAsync(b1.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 300m });

        var aging = await _env.Payables.GetAgingReportAsync(null);
        var apLedger = await _env.Journal.GetAccountLedgerAsync(a["2000"], null, null);

        apLedger.ClosingBalance.Should().Be(aging.Totals.Total).And.Be(1400m);
    }
}
