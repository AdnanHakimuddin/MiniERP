using MiniERP.Application.Abstractions;
using MiniERP.Domain.Accounting;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Application.Posting;

public interface IPostingService
{
    Task<JournalEntry> PostBillApprovalAsync(Bill bill);
    Task<JournalEntry> PostBillPaymentAsync(Bill bill, Payment payment);
    Task<JournalEntry> PostInvoiceApprovalAsync(Invoice invoice);
    Task<JournalEntry> PostReceiptAsync(Invoice invoice, Receipt receipt);
}

/// <summary>Resolves the accounts and stages the journal entry on the unit of work (caller saves).</summary>
public class PostingService : IPostingService
{
    private readonly IUnitOfWork _uow;
    public PostingService(IUnitOfWork uow) => _uow = uow;

    public async Task<JournalEntry> PostBillApprovalAsync(Bill bill)
    {
        var expense = bill.ExpenseAccountId ?? await AccountIdAsync(SystemAccounts.OperatingExpenses);
        var ap = await AccountIdAsync(SystemAccounts.AccountsPayable);
        return await StageAsync(PostingRules.ForBillApproval(bill, expense, ap));
    }

    public async Task<JournalEntry> PostBillPaymentAsync(Bill bill, Payment payment)
    {
        var ap = await AccountIdAsync(SystemAccounts.AccountsPayable);
        var cash = await AccountIdAsync(SystemAccounts.Cash);
        return await StageAsync(PostingRules.ForBillPayment(bill, payment, ap, cash));
    }

    public async Task<JournalEntry> PostInvoiceApprovalAsync(Invoice invoice)
    {
        var ar = await AccountIdAsync(SystemAccounts.AccountsReceivable);
        var revenue = invoice.RevenueAccountId ?? await AccountIdAsync(SystemAccounts.SalesRevenue);
        return await StageAsync(PostingRules.ForInvoiceApproval(invoice, ar, revenue));
    }

    public async Task<JournalEntry> PostReceiptAsync(Invoice invoice, Receipt receipt)
    {
        var ar = await AccountIdAsync(SystemAccounts.AccountsReceivable);
        var cash = await AccountIdAsync(SystemAccounts.Cash);
        return await StageAsync(PostingRules.ForReceipt(invoice, receipt, ar, cash));
    }

    private async Task<JournalEntry> StageAsync(JournalEntry entry)
    {
        await _uow.JournalEntries.AddAsync(entry);
        return entry;
    }

    private async Task<Guid> AccountIdAsync(string code)
    {
        var account = (await _uow.Accounts.ListAsync(a => a.Code == code && a.IsActive)).FirstOrDefault();
        return account?.Id ?? throw new DomainException(
            $"System account {code} is missing or inactive; it is required for automatic posting.");
    }
}
