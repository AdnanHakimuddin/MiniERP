using MiniERP.Domain.Common;
using MiniERP.Domain.Enums;

namespace MiniERP.Domain.Entities;

/// <summary>A ledger account in the chart of accounts.</summary>
public class Account : BaseEntity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Assets and expenses increase with debits; the others increase with credits.</summary>
    public bool IsDebitNormal => Type is AccountType.Asset or AccountType.Expense;

    /// <summary>Balance contribution in the account's natural direction.</summary>
    public decimal NaturalAmount(decimal debit, decimal credit) => IsDebitNormal ? debit - credit : credit - debit;
}
