using FluentAssertions;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;
using MiniERP.UnitTests.Support;

namespace MiniERP.UnitTests.Services;

public class ReceivablesServiceTests : IDisposable
{
    private readonly TestEnv _env = new();
    public void Dispose() => _env.Dispose();

    [Fact]
    public async Task ApproveInvoice_PostsBalancedEntry_DebitReceivables_CreditRevenue()
    {
        var a = await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();

        var invoice = await _env.ApprovedInvoiceAsync(customer.Id, "INV-1", 2000m, 30);

        invoice.Status.Should().Be(DocumentStatus.Approved);
        var entry = await _env.Journal.GetAsync(invoice.JournalEntryId!.Value);
        entry.Source.Should().Be(JournalSource.Invoice);
        entry.TotalDebit.Should().Be(entry.TotalCredit).And.Be(2000m);
        entry.Lines.Single(l => l.Debit > 0).AccountId.Should().Be(a["1100"]);
        entry.Lines.Single(l => l.Credit > 0).AccountId.Should().Be(a["4000"]);
    }

    [Fact]
    public async Task ApproveInvoice_Twice_Throws()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var invoice = await _env.ApprovedInvoiceAsync(customer.Id, "INV-1", 100m, 30);

        var act = () => _env.Receivables.ApproveInvoiceAsync(invoice.Id);

        await act.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task CreateInvoice_DuplicateNumber_ThrowsConflict()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var request = new CreateInvoiceRequest { CustomerId = customer.Id, Number = "INV-1", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today };
        await _env.Receivables.CreateInvoiceAsync(request);

        var act = () => _env.Receivables.CreateInvoiceAsync(request);

        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task CreateInvoice_RevenueAccountOfWrongType_Throws()
    {
        var a = await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();

        var act = () => _env.Receivables.CreateInvoiceAsync(new CreateInvoiceRequest
        {
            CustomerId = customer.Id, Number = "INV-1", Amount = 5m, IssueDate = _env.Today, DueDate = _env.Today,
            RevenueAccountId = a["5000"]
        });

        await act.Should().ThrowAsync<DomainException>().WithMessage("*Revenue*");
    }

    [Fact]
    public async Task Receipt_Partial_PostsDebitCashCreditReceivables_AndKeepsInvoiceApproved()
    {
        var a = await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var invoice = await _env.ApprovedInvoiceAsync(customer.Id, "INV-1", 1000m, 30);

        var receipt = await _env.Receivables.ReceivePaymentAsync(invoice.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 400m });

        var entry = await _env.Journal.GetAsync(receipt.JournalEntryId!.Value);
        entry.Source.Should().Be(JournalSource.Receipt);
        entry.Lines.Single(l => l.Debit > 0).AccountId.Should().Be(a["1000"]);
        entry.Lines.Single(l => l.Credit > 0).AccountId.Should().Be(a["1100"]);
        (await _env.Receivables.GetInvoiceAsync(invoice.Id)).Outstanding.Should().Be(600m);
    }

    [Fact]
    public async Task Receipt_InFull_MarksInvoicePaid_AndOverReceiptIsRejected()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var invoice = await _env.ApprovedInvoiceAsync(customer.Id, "INV-1", 500m, -10);
        await _env.Receivables.ReceivePaymentAsync(invoice.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 500m });

        (await _env.Receivables.GetInvoiceAsync(invoice.Id)).Status.Should().Be(DocumentStatus.Paid);
        var act = () => _env.Receivables.ReceivePaymentAsync(invoice.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 1m });
        await act.Should().ThrowAsync<DomainException>();
    }

    [Fact]
    public async Task Invoice_ApprovedAndPastDue_IsReportedAsOverdue()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var invoice = await _env.ApprovedInvoiceAsync(customer.Id, "INV-1", 100m, -1);
        invoice.Status.Should().Be(DocumentStatus.Overdue);
    }

    [Fact]
    public async Task Aging_PlacesOutstandingAmountsInTheCorrectBuckets()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync("Gamma Retail");
        await _env.ApprovedInvoiceAsync(customer.Id, "I-1", 100m, 15);
        await _env.ApprovedInvoiceAsync(customer.Id, "I-2", 200m, -31);
        await _env.ApprovedInvoiceAsync(customer.Id, "I-3", 300m, -90);
        await _env.ApprovedInvoiceAsync(customer.Id, "I-4", 400m, -91);

        var report = await _env.Receivables.GetAgingReportAsync(null);

        var row = report.Rows.Should().ContainSingle().Subject;
        row.Days0To30.Should().Be(100m);
        row.Days31To60.Should().Be(200m);
        row.Days61To90.Should().Be(300m);
        row.Over90.Should().Be(400m);
    }

    [Fact]
    public async Task Aging_ExcludesDraftAndFullyPaidInvoices_AndNetsPartialReceipts()
    {
        await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        await _env.Receivables.CreateInvoiceAsync(new CreateInvoiceRequest
        {
            CustomerId = customer.Id, Number = "DRAFT", Amount = 999m, IssueDate = _env.Today.AddDays(-80), DueDate = _env.Today.AddDays(-70)
        });
        var paid = await _env.ApprovedInvoiceAsync(customer.Id, "PAID", 100m, -50);
        await _env.Receivables.ReceivePaymentAsync(paid.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 100m });
        var partial = await _env.ApprovedInvoiceAsync(customer.Id, "PART", 800m, -50);
        await _env.Receivables.ReceivePaymentAsync(partial.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 300m });

        var report = await _env.Receivables.GetAgingReportAsync(null);

        report.Totals.Total.Should().Be(500m);
        report.Totals.Days31To60.Should().Be(500m);
    }

    [Fact]
    public async Task Receivables_ControlAccountMatchesAgingTotal()
    {
        var a = await _env.SeedChartAsync();
        var customer = await _env.AddCustomerAsync();
        var i1 = await _env.ApprovedInvoiceAsync(customer.Id, "I-1", 1500m, -70);
        await _env.ApprovedInvoiceAsync(customer.Id, "I-2", 500m, 10);
        await _env.Receivables.ReceivePaymentAsync(i1.Id, new CreateSettlementRequest { Date = _env.Today, Amount = 600m });

        var aging = await _env.Receivables.GetAgingReportAsync(null);
        var arLedger = await _env.Journal.GetAccountLedgerAsync(a["1100"], null, null);

        arLedger.ClosingBalance.Should().Be(aging.Totals.Total).And.Be(1400m);
    }

    [Fact]
    public async Task CreateCustomer_DuplicateName_ThrowsConflict()
    {
        await _env.AddCustomerAsync("Same Name");
        var act = () => _env.AddCustomerAsync("Same Name");
        await act.Should().ThrowAsync<ConflictException>();
    }
}
