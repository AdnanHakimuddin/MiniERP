using MiniERP.Domain.Common;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Domain.Entities;

/// <summary>Shared lifecycle of bills (payables) and invoices (receivables).</summary>
public abstract class TradeDocument : BaseEntity
{
    public string Number { get; set; } = "";
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public decimal PaidAmount { get; private set; }
    public DocumentStatus Status { get; private set; } = DocumentStatus.Draft;
    public Guid? JournalEntryId { get; set; }

    public decimal Outstanding => Amount - PaidAmount;

    /// <summary>Status including the derived Overdue state (Approved and past due date).</summary>
    public DocumentStatus GetEffectiveStatus(DateTime asOf) =>
        Status == DocumentStatus.Approved && DueDate.Date < asOf.Date ? DocumentStatus.Overdue : Status;

    public void Approve()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only a Draft document can be approved (current status: {Status}).");
        if (Amount <= 0)
            throw new DomainException("A document must have a positive amount to be approved.");
        Status = DocumentStatus.Approved;
    }

    protected void ApplySettlement(decimal amount)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Payments can only be applied to an Approved document (current status: {Status}).");
        if (amount <= 0)
            throw new DomainException("The amount must be greater than zero.");
        if (decimal.Round(amount, 2) != amount)
            throw new DomainException("Amounts support at most two decimal places.");
        if (amount > Outstanding)
            throw new DomainException($"The amount exceeds the outstanding balance of {Outstanding:0.00}.");

        PaidAmount += amount;
        if (Outstanding == 0) Status = DocumentStatus.Paid;
    }
}

public class Bill : TradeDocument
{
    public Guid VendorId { get; set; }
    public Vendor Vendor { get; set; } = null!;
    public Guid? ExpenseAccountId { get; set; }
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public void ApplyPayment(decimal amount) => ApplySettlement(amount);
}

public class Invoice : TradeDocument
{
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;
    public Guid? RevenueAccountId { get; set; }
    public ICollection<Receipt> Receipts { get; set; } = new List<Receipt>();

    public void ApplyReceipt(decimal amount) => ApplySettlement(amount);
}

public class Payment : BaseEntity
{
    public Guid BillId { get; set; }
    public Bill Bill { get; set; } = null!;
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public Guid? JournalEntryId { get; set; }
}

public class Receipt : BaseEntity
{
    public Guid InvoiceId { get; set; }
    public Invoice Invoice { get; set; } = null!;
    public DateTime ReceiptDate { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public Guid? JournalEntryId { get; set; }
}
