using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;

namespace MiniERP.Application.Posting;

/// <summary>
/// Pure functions that translate business documents into balanced journal entries.
///   Bill approved     : Dr Expense          / Cr Accounts Payable
///   Bill payment      : Dr Accounts Payable / Cr Cash
///   Invoice approved  : Dr Accounts Receivable / Cr Revenue
///   Receipt           : Dr Cash             / Cr Accounts Receivable
/// </summary>
public static class PostingRules
{
    public static JournalEntry ForBillApproval(Bill bill, Guid expenseAccountId, Guid payablesAccountId) =>
        JournalEntry.Create(bill.IssueDate, $"Bill {bill.Number} approved",
            new[]
            {
                new JournalLineInput(expenseAccountId, bill.Amount, 0, bill.Description),
                new JournalLineInput(payablesAccountId, 0, bill.Amount, $"Bill {bill.Number}")
            }, JournalSource.Bill, bill.Id);

    public static JournalEntry ForBillPayment(Bill bill, Payment payment, Guid payablesAccountId, Guid cashAccountId) =>
        JournalEntry.Create(payment.PaymentDate, $"Payment for bill {bill.Number}",
            new[]
            {
                new JournalLineInput(payablesAccountId, payment.Amount, 0, $"Bill {bill.Number}"),
                new JournalLineInput(cashAccountId, 0, payment.Amount, payment.Reference)
            }, JournalSource.BillPayment, payment.Id);

    public static JournalEntry ForInvoiceApproval(Invoice invoice, Guid receivablesAccountId, Guid revenueAccountId) =>
        JournalEntry.Create(invoice.IssueDate, $"Invoice {invoice.Number} approved",
            new[]
            {
                new JournalLineInput(receivablesAccountId, invoice.Amount, 0, $"Invoice {invoice.Number}"),
                new JournalLineInput(revenueAccountId, 0, invoice.Amount, invoice.Description)
            }, JournalSource.Invoice, invoice.Id);

    public static JournalEntry ForReceipt(Invoice invoice, Receipt receipt, Guid receivablesAccountId, Guid cashAccountId) =>
        JournalEntry.Create(receipt.ReceiptDate, $"Receipt for invoice {invoice.Number}",
            new[]
            {
                new JournalLineInput(cashAccountId, receipt.Amount, 0, receipt.Reference),
                new JournalLineInput(receivablesAccountId, 0, receipt.Amount, $"Invoice {invoice.Number}")
            }, JournalSource.Receipt, receipt.Id);
}
