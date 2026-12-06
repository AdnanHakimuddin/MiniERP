using MiniERP.Application.Common;
using MiniERP.Application.Dtos;

namespace MiniERP.Application.Services;

public interface IAccountService
{
    Task<PagedResult<AccountDto>> ListAsync(AccountQuery query);
    Task<AccountDto> GetAsync(Guid id);
    Task<AccountDto> CreateAsync(CreateAccountRequest request);
    Task<AccountDto> UpdateAsync(Guid id, UpdateAccountRequest request);
    Task DeleteAsync(Guid id);
}

public interface IJournalService
{
    Task<JournalEntryDto> CreateAsync(CreateJournalEntryRequest request);
    Task<JournalEntryDto> GetAsync(Guid id);
    Task<PagedResult<JournalEntryDto>> ListAsync(JournalEntryQuery query);
    Task<AccountLedgerDto> GetAccountLedgerAsync(Guid accountId, DateTime? from, DateTime? to);
    Task<TrialBalanceDto> GetTrialBalanceAsync(DateTime? asOf);
    Task<TrialBalanceV2Dto> GetTrialBalanceV2Async(DateTime? asOf);
}

public interface IPayablesService
{
    Task<PagedResult<PartyDto>> ListVendorsAsync(PartyQuery query);
    Task<PartyDto> GetVendorAsync(Guid id);
    Task<PartyDto> CreateVendorAsync(CreatePartyRequest request);
    Task<PartyDto> UpdateVendorAsync(Guid id, UpdatePartyRequest request);

    Task<PagedResult<BillDto>> ListBillsAsync(DocumentQuery query);
    Task<BillDto> GetBillAsync(Guid id);
    Task<BillDto> CreateBillAsync(CreateBillRequest request);
    Task<BillDto> ApproveBillAsync(Guid id);
    Task<SettlementDto> PayBillAsync(Guid id, CreateSettlementRequest request);
    Task<List<SettlementDto>> ListPaymentsAsync(Guid billId);
    Task<AgingReportDto> GetAgingReportAsync(DateTime? asOf);
}

public interface IReceivablesService
{
    Task<PagedResult<PartyDto>> ListCustomersAsync(PartyQuery query);
    Task<PartyDto> GetCustomerAsync(Guid id);
    Task<PartyDto> CreateCustomerAsync(CreatePartyRequest request);
    Task<PartyDto> UpdateCustomerAsync(Guid id, UpdatePartyRequest request);

    Task<PagedResult<InvoiceDto>> ListInvoicesAsync(DocumentQuery query);
    Task<InvoiceDto> GetInvoiceAsync(Guid id);
    Task<InvoiceDto> CreateInvoiceAsync(CreateInvoiceRequest request);
    Task<InvoiceDto> ApproveInvoiceAsync(Guid id);
    Task<SettlementDto> ReceivePaymentAsync(Guid id, CreateSettlementRequest request);
    Task<List<SettlementDto>> ListReceiptsAsync(Guid invoiceId);
    Task<AgingReportDto> GetAgingReportAsync(DateTime? asOf);
}

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request);
    Task<AuthResponse> RefreshAsync(string refreshToken);
    Task RevokeAsync(string refreshToken);
    Task<UserDto> RegisterAsync(RegisterUserRequest request);
}

public interface IAuditService
{
    Task<PagedResult<AuditLogDto>> ListAsync(AuditQuery query);
}
