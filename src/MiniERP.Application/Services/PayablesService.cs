using System.Linq.Expressions;
using AutoMapper;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Posting;
using MiniERP.Application.Reports;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Application.Services;

public class PayablesService : IPayablesService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly IPostingService _posting;
    private readonly IDateTimeProvider _clock;

    public PayablesService(IUnitOfWork uow, IMapper mapper, IPostingService posting, IDateTimeProvider clock)
    {
        _uow = uow; _mapper = mapper; _posting = posting; _clock = clock;
    }

    // ---------- Vendors ----------
    public async Task<PagedResult<PartyDto>> ListVendorsAsync(PartyQuery query)
    {
        var filters = new List<Expression<Func<Vendor, bool>>>();
        if (query.IsActive.HasValue) { var v = query.IsActive.Value; filters.Add(x => x.IsActive == v); }
        if (!string.IsNullOrWhiteSpace(query.Search)) { var s = query.Search.Trim(); filters.Add(x => x.Name.Contains(s)); }
        var page = await _uow.Vendors.PageAsync(filters, query, "Name");
        return page.Map(x => _mapper.Map<PartyDto>(x));
    }

    public async Task<PartyDto> GetVendorAsync(Guid id) => _mapper.Map<PartyDto>(await LoadVendorAsync(id));

    public async Task<PartyDto> CreateVendorAsync(CreatePartyRequest request)
    {
        var name = request.Name.Trim();
        if (await _uow.Vendors.AnyAsync(v => v.Name == name))
            throw new ConflictException($"A vendor named '{name}' already exists.");
        var vendor = new Vendor { Name = name, Email = request.Email, Phone = request.Phone };
        await _uow.Vendors.AddAsync(vendor);
        await _uow.SaveChangesAsync();
        return _mapper.Map<PartyDto>(vendor);
    }

    public async Task<PartyDto> UpdateVendorAsync(Guid id, UpdatePartyRequest request)
    {
        var vendor = await LoadVendorAsync(id);
        vendor.Name = request.Name.Trim();
        vendor.Email = request.Email;
        vendor.Phone = request.Phone;
        vendor.IsActive = request.IsActive;
        await _uow.SaveChangesAsync();
        return _mapper.Map<PartyDto>(vendor);
    }

    // ---------- Bills ----------
    public async Task<PagedResult<BillDto>> ListBillsAsync(DocumentQuery query)
    {
        var today = _clock.Today;
        var filters = new List<Expression<Func<Bill, bool>>>();
        if (query.PartyId.HasValue) { var p = query.PartyId.Value; filters.Add(b => b.VendorId == p); }
        if (query.DueFrom.HasValue) { var f = query.DueFrom.Value.Date; filters.Add(b => b.DueDate >= f); }
        if (query.DueTo.HasValue) { var t = query.DueTo.Value.Date; filters.Add(b => b.DueDate <= t); }
        if (!string.IsNullOrWhiteSpace(query.Search)) { var s = query.Search.Trim(); filters.Add(b => b.Number.Contains(s)); }
        if (query.Status.HasValue)
        {
            switch (query.Status.Value)
            {
                case DocumentStatus.Overdue:
                    filters.Add(b => b.Status == DocumentStatus.Approved && b.DueDate < today); break;
                case DocumentStatus.Approved:
                    filters.Add(b => b.Status == DocumentStatus.Approved && b.DueDate >= today); break;
                default:
                    var st = query.Status.Value; filters.Add(b => b.Status == st); break;
            }
        }
        var page = await _uow.Bills.PageAsync(filters, query, "DueDate", "Vendor");
        return page.Map(ToDto);
    }

    public async Task<BillDto> GetBillAsync(Guid id) => ToDto(await LoadBillAsync(id));

    public async Task<BillDto> CreateBillAsync(CreateBillRequest request)
    {
        var vendor = await LoadVendorAsync(request.VendorId);
        if (!vendor.IsActive) throw new DomainException("The vendor is inactive.");

        var number = request.Number.Trim();
        if (await _uow.Bills.AnyAsync(b => b.Number == number && b.VendorId == request.VendorId))
            throw new ConflictException($"Bill '{number}' already exists for this vendor.");

        if (request.ExpenseAccountId.HasValue)
        {
            var acct = await _uow.Accounts.GetByIdAsync(request.ExpenseAccountId.Value)
                       ?? throw new NotFoundException(nameof(Account), request.ExpenseAccountId.Value);
            if (acct.Type != AccountType.Expense)
                throw new DomainException("The expense account must be of type Expense.");
        }

        var bill = new Bill
        {
            VendorId = vendor.Id,
            Number = number,
            IssueDate = request.IssueDate.Date,
            DueDate = request.DueDate.Date,
            Amount = request.Amount,
            Description = request.Description,
            ExpenseAccountId = request.ExpenseAccountId
        };
        await _uow.Bills.AddAsync(bill);
        await _uow.SaveChangesAsync();
        return await GetBillAsync(bill.Id);
    }

    /// <summary>Approves a draft bill and posts Dr Expense / Cr Accounts Payable atomically.</summary>
    public async Task<BillDto> ApproveBillAsync(Guid id)
    {
        var bill = await LoadBillAsync(id);
        bill.Approve();
        var entry = await _posting.PostBillApprovalAsync(bill);
        bill.JournalEntryId = entry.Id;
        await _uow.SaveChangesAsync();
        return ToDto(bill);
    }

    public async Task<SettlementDto> PayBillAsync(Guid id, CreateSettlementRequest request)
    {
        var bill = await LoadBillAsync(id);
        bill.ApplyPayment(request.Amount);

        var payment = new Payment
        {
            BillId = bill.Id,
            PaymentDate = request.Date.Date,
            Amount = request.Amount,
            Reference = request.Reference
        };
        var entry = await _posting.PostBillPaymentAsync(bill, payment);
        payment.JournalEntryId = entry.Id;
        await _uow.Payments.AddAsync(payment);
        await _uow.SaveChangesAsync();
        return _mapper.Map<SettlementDto>(payment);
    }

    public async Task<List<SettlementDto>> ListPaymentsAsync(Guid billId)
    {
        await LoadBillAsync(billId);
        var payments = await _uow.Payments.ListAsync(p => p.BillId == billId);
        return payments.OrderBy(p => p.PaymentDate).Select(p => _mapper.Map<SettlementDto>(p)).ToList();
    }

    public async Task<AgingReportDto> GetAgingReportAsync(DateTime? asOf)
    {
        var date = (asOf ?? _clock.Today).Date;
        var bills = await _uow.Bills.ListAsync(b => b.Status == DocumentStatus.Approved, "Vendor");
        return AgingReportBuilder.Build(
            bills.Select(b => new AgingItem(b.VendorId, b.Vendor.Name, b.DueDate, b.Outstanding)), date);
    }

    private BillDto ToDto(Bill bill)
    {
        var dto = _mapper.Map<BillDto>(bill);
        dto.Status = bill.GetEffectiveStatus(_clock.Today);
        return dto;
    }

    private async Task<Vendor> LoadVendorAsync(Guid id) =>
        await _uow.Vendors.GetByIdAsync(id) ?? throw new NotFoundException(nameof(Vendor), id);

    private async Task<Bill> LoadBillAsync(Guid id) =>
        await _uow.Bills.GetByIdAsync(id, "Vendor") ?? throw new NotFoundException(nameof(Bill), id);
}
