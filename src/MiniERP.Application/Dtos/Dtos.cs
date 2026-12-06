using MiniERP.Application.Common;
using MiniERP.Domain.Enums;

namespace MiniERP.Application.Dtos;

// ---------- Accounts ----------
public class AccountDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; }
}
public class CreateAccountRequest
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public string? Description { get; set; }
}
public class UpdateAccountRequest
{
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}
public class AccountQuery : PageQuery
{
    public AccountType? Type { get; set; }
    public bool? IsActive { get; set; }
}

// ---------- Journal ----------
public class JournalLineRequest
{
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Memo { get; set; }
}
public class CreateJournalEntryRequest
{
    public DateTime Date { get; set; }
    public string Description { get; set; } = "";
    public List<JournalLineRequest> Lines { get; set; } = new();
}
public class JournalLineDto
{
    public Guid AccountId { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Memo { get; set; }
}
public class JournalEntryDto
{
    public Guid Id { get; set; }
    public string EntryNumber { get; set; } = "";
    public DateTime Date { get; set; }
    public string Description { get; set; } = "";
    public JournalSource Source { get; set; }
    public Guid? SourceId { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public List<JournalLineDto> Lines { get; set; } = new();
}
public class JournalEntryQuery : PageQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public Guid? AccountId { get; set; }
    public JournalSource? Source { get; set; }
}

// ---------- Ledger reports ----------
public class LedgerLineDto
{
    public DateTime Date { get; set; }
    public string EntryNumber { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    /// <summary>Balance in the account's natural direction after this line.</summary>
    public decimal RunningBalance { get; set; }
}
public class AccountLedgerDto
{
    public Guid AccountId { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public AccountType AccountType { get; set; }
    public decimal OpeningBalance { get; set; }
    public decimal ClosingBalance { get; set; }
    public List<LedgerLineDto> Lines { get; set; } = new();
}
public class TrialBalanceLineDto
{
    public Guid AccountId { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public AccountType AccountType { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
public class TrialBalanceDto
{
    public DateTime AsOf { get; set; }
    public List<TrialBalanceLineDto> Lines { get; set; } = new();
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public bool IsBalanced { get; set; }
}
public class TrialBalanceGroupDto
{
    public AccountType AccountType { get; set; }
    public List<TrialBalanceLineDto> Lines { get; set; } = new();
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
}
/// <summary>v2 of the trial balance: grouped by account type, with a difference figure.</summary>
public class TrialBalanceV2Dto
{
    public DateTime AsOf { get; set; }
    public List<TrialBalanceGroupDto> Groups { get; set; } = new();
    public int AccountCount { get; set; }
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
    public decimal Difference { get; set; }
    public bool IsBalanced { get; set; }
}

// ---------- Parties ----------
public class PartyDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public bool IsActive { get; set; }
}
public class CreatePartyRequest
{
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public string? Phone { get; set; }
}
public class UpdatePartyRequest : CreatePartyRequest
{
    public bool IsActive { get; set; } = true;
}

// ---------- Bills / invoices ----------
public class CreateBillRequest
{
    public Guid VendorId { get; set; }
    public string Number { get; set; } = "";
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid? ExpenseAccountId { get; set; }
}
public class CreateInvoiceRequest
{
    public Guid CustomerId { get; set; }
    public string Number { get; set; } = "";
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public decimal Amount { get; set; }
    public string? Description { get; set; }
    public Guid? RevenueAccountId { get; set; }
}
public class BillDto
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid VendorId { get; set; }
    public string VendorName { get; set; } = "";
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Outstanding { get; set; }
    public DocumentStatus Status { get; set; }
    public string? Description { get; set; }
    public Guid? JournalEntryId { get; set; }
}
public class InvoiceDto
{
    public Guid Id { get; set; }
    public string Number { get; set; } = "";
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public DateTime IssueDate { get; set; }
    public DateTime DueDate { get; set; }
    public decimal Amount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Outstanding { get; set; }
    public DocumentStatus Status { get; set; }
    public string? Description { get; set; }
    public Guid? JournalEntryId { get; set; }
}
public class DocumentQuery : PageQuery
{
    public Guid? PartyId { get; set; }
    public DocumentStatus? Status { get; set; }
    public DateTime? DueFrom { get; set; }
    public DateTime? DueTo { get; set; }
}
public class PartyQuery : PageQuery
{
    public bool? IsActive { get; set; }
}

// ---------- Payments / receipts ----------
public class CreateSettlementRequest
{
    public DateTime Date { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
}
public class SettlementDto
{
    public Guid Id { get; set; }
    public DateTime Date { get; set; }
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
    public Guid? JournalEntryId { get; set; }
}

// ---------- Aging ----------
public class AgingRowDto
{
    public Guid PartyId { get; set; }
    public string PartyName { get; set; } = "";
    public decimal Days0To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    public decimal Total => Days0To30 + Days31To60 + Days61To90 + Over90;
}
public class AgingReportDto
{
    public DateTime AsOf { get; set; }
    public List<AgingRowDto> Rows { get; set; } = new();
    public AgingRowDto Totals { get; set; } = new() { PartyName = "TOTAL" };
}

// ---------- Auth ----------
public class LoginRequest
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
}
public class RefreshRequest
{
    public string RefreshToken { get; set; } = "";
}
public class RegisterUserRequest
{
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public UserRole Role { get; set; } = UserRole.Viewer;
}
public class AuthResponse
{
    public string AccessToken { get; set; } = "";
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public string RefreshToken { get; set; } = "";
    public string Username { get; set; } = "";
    public UserRole Role { get; set; }
}
public class UserDto
{
    public Guid Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; }
}

// ---------- Audit ----------
public class AuditLogDto
{
    public Guid Id { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string? Changes { get; set; }
}
public class AuditQuery : PageQuery
{
    public string? EntityName { get; set; }
    public string? EntityId { get; set; }
    public string? UserName { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}
