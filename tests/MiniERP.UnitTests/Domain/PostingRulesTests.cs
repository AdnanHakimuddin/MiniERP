using FluentAssertions;
using MiniERP.Application.Posting;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;

namespace MiniERP.UnitTests.Domain;

public class PostingRulesTests
{
    private static readonly Guid Expense = Guid.NewGuid();
    private static readonly Guid Payable = Guid.NewGuid();
    private static readonly Guid Receivable = Guid.NewGuid();
    private static readonly Guid Revenue = Guid.NewGuid();
    private static readonly Guid Cash = Guid.NewGuid();
    private static readonly DateTime Date = new(2026, 3, 10);

    private static Bill NewBill() => new() { Number = "B-9", Amount = 1250m, IssueDate = Date, DueDate = Date.AddDays(30), Description = "Stationery" };
    private static Invoice NewInvoice() => new() { Number = "I-9", Amount = 4000m, IssueDate = Date, DueDate = Date.AddDays(30) };

    [Fact]
    public void BillApproval_DebitsExpense_CreditsPayables()
    {
        var bill = NewBill();
        var entry = PostingRules.ForBillApproval(bill, Expense, Payable);

        entry.Lines.Single(l => l.AccountId == Expense).Debit.Should().Be(1250m);
        entry.Lines.Single(l => l.AccountId == Payable).Credit.Should().Be(1250m);
        entry.Source.Should().Be(JournalSource.Bill);
        entry.SourceId.Should().Be(bill.Id);
        entry.Date.Should().Be(Date);
        entry.TotalDebit.Should().Be(entry.TotalCredit);
    }

    [Fact]
    public void BillPayment_DebitsPayables_CreditsCash()
    {
        var bill = NewBill();
        var payment = new Payment { PaymentDate = Date.AddDays(5), Amount = 500m, Reference = "TRF-1" };
        var entry = PostingRules.ForBillPayment(bill, payment, Payable, Cash);

        entry.Lines.Single(l => l.AccountId == Payable).Debit.Should().Be(500m);
        entry.Lines.Single(l => l.AccountId == Cash).Credit.Should().Be(500m);
        entry.Source.Should().Be(JournalSource.BillPayment);
        entry.Date.Should().Be(Date.AddDays(5));
    }

    [Fact]
    public void InvoiceApproval_DebitsReceivables_CreditsRevenue()
    {
        var invoice = NewInvoice();
        var entry = PostingRules.ForInvoiceApproval(invoice, Receivable, Revenue);

        entry.Lines.Single(l => l.AccountId == Receivable).Debit.Should().Be(4000m);
        entry.Lines.Single(l => l.AccountId == Revenue).Credit.Should().Be(4000m);
        entry.Source.Should().Be(JournalSource.Invoice);
        entry.SourceId.Should().Be(invoice.Id);
    }

    [Fact]
    public void Receipt_DebitsCash_CreditsReceivables()
    {
        var invoice = NewInvoice();
        var receipt = new Receipt { ReceiptDate = Date.AddDays(9), Amount = 1500m };
        var entry = PostingRules.ForReceipt(invoice, receipt, Receivable, Cash);

        entry.Lines.Single(l => l.AccountId == Cash).Debit.Should().Be(1500m);
        entry.Lines.Single(l => l.AccountId == Receivable).Credit.Should().Be(1500m);
        entry.Source.Should().Be(JournalSource.Receipt);
    }
}
