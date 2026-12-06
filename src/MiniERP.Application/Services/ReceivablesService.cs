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

public class ReceivablesService : IReceivablesService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly IPostingService _posting;
    private readonly IDateTimeProvider _clock;

    public ReceivablesService(IUnitOfWork uow, IMapper mapper, IPostingService posting, IDateTimeProvider clock)
    {
        _uow = uow; _mapper = mapper; _posting = posting; _clock = clock;
    }

    // ---------- Customers ----------
    public async Task<PagedResult<PartyDto>> ListCustomersAsync(PartyQuery query)
    {
        var filters = new List<Expression<Func<Customer, bool>>>();
        if (query.IsActive.HasValue) { var v = query.IsActive.Value; filters.Add(x => x.IsActive == v); }
        if (!string.IsNullOrWhiteSpace(query.Search)) { var s = query.Search.Trim(); filters.Add(x => x.Name.Contains(s)); }
        var page = await _uow.Customers.PageAsync(filters, query, "Name");
        return page.Map(x => _mapper.Map<PartyDto>(x));
    }

    public async Task<PartyDto> GetCustomerAsync(Guid id) => _mapper.Map<PartyDto>(await LoadCustomerAsync(id));

    public async Task<PartyDto> CreateCustomerAsync(CreatePartyRequest request)
    {
        var name = request.Name.Trim();
        if (await _uow.Customers.AnyAsync(c => c.Name == name))
            throw new ConflictException($"A customer named '{name}' already exists.");
        var customer = new Customer { Name = name, Email = request.Email, Phone = request.Phone };
        await _uow.Customers.AddAsync(customer);
        await _uow.SaveChangesAsync();
        return _mapper.Map<PartyDto>(customer);
    }

    public async Task<PartyDto> UpdateCustomerAsync(Guid id, UpdatePartyRequest request)
    {
        var customer = await LoadCustomerAsync(id);
        customer.Name = request.Name.Trim();
        customer.Email = request.Email;
        customer.Phone = request.Phone;
        customer.IsActive = request.IsActive;
        await _uow.SaveChangesAsync();
        return _mapper.Map<PartyDto>(customer);
    }

    // ---------- Invoices ----------
    public async Task<PagedResult<InvoiceDto>> ListInvoicesAsync(DocumentQuery query)
    {
        var today = _clock.Today;
        var filters = new List<Expression<Func<Invoice, bool>>>();
        if (query.PartyId.HasValue) { var p = query.PartyId.Value; filters.Add(i => i.CustomerId == p); }
        if (query.DueFrom.HasValue) { var f = query.DueFrom.Value.Date; filters.Add(i => i.DueDate >= f); }
        if (query.DueTo.HasValue) { var t = query.DueTo.Value.Date; filters.Add(i => i.DueDate <= t); }
        if (!string.IsNullOrWhiteSpace(query.Search)) { var s = query.Search.Trim(); filters.Add(i => i.Number.Contains(s)); }
        if (query.Status.HasValue)
        {
            switch (query.Status.Value)
            {
                case DocumentStatus.Overdue:
                    filters.Add(i => i.Status == DocumentStatus.Approved && i.DueDate < today); break;
                case DocumentStatus.Approved:
                    filters.Add(i => i.Status == DocumentStatus.Approved && i.DueDate >= today); break;
                default:
                    var st = query.Status.Value; filters.Add(i => i.Status == st); break;
            }
        }
        var page = await _uow.Invoices.PageAsync(filters, query, "DueDate", "Customer");
        return page.Map(ToDto);
    }

    public async Task<InvoiceDto> GetInvoiceAsync(Guid id) => ToDto(await LoadInvoiceAsync(id));

    public async Task<InvoiceDto> CreateInvoiceAsync(CreateInvoiceRequest request)
    {
        var customer = await LoadCustomerAsync(request.CustomerId);
        if (!customer.IsActive) throw new DomainException("The customer is inactive.");

        var number = request.Number.Trim();
        if (await _uow.Invoices.AnyAsync(i => i.Number == number))
            throw new ConflictException($"Invoice '{number}' already exists.");

        if (request.RevenueAccountId.HasValue)
        {
            var acct = await _uow.Accounts.GetByIdAsync(request.RevenueAccountId.Value)
                       ?? throw new NotFoundException(nameof(Account), request.RevenueAccountId.Value);
            if (acct.Type != AccountType.Revenue)
                throw new DomainException("The revenue account must be of type Revenue.");
        }

        var invoice = new Invoice
        {
            CustomerId = customer.Id,
            Number = number,
            IssueDate = request.IssueDate.Date,
            DueDate = request.DueDate.Date,
            Amount = request.Amount,
            Description = request.Description,
            RevenueAccountId = request.RevenueAccountId
        };
        await _uow.Invoices.AddAsync(invoice);
        await _uow.SaveChangesAsync();
        return await GetInvoiceAsync(invoice.Id);
    }

    /// <summary>Approves a draft invoice and posts Dr Accounts Receivable / Cr Revenue atomically.</summary>
    public async Task<InvoiceDto> ApproveInvoiceAsync(Guid id)
    {
        var invoice = await LoadInvoiceAsync(id);
        invoice.Approve();
        var entry = await _posting.PostInvoiceApprovalAsync(invoice);
        invoice.JournalEntryId = entry.Id;
        await _uow.SaveChangesAsync();
        return ToDto(invoice);
    }

    public async Task<SettlementDto> ReceivePaymentAsync(Guid id, CreateSettlementRequest request)
    {
        var invoice = await LoadInvoiceAsync(id);
        invoice.ApplyReceipt(request.Amount);

        var receipt = new Receipt
        {
            InvoiceId = invoice.Id,
            ReceiptDate = request.Date.Date,
            Amount = request.Amount,
            Reference = request.Reference
        };
        var entry = await _posting.PostReceiptAsync(invoice, receipt);
        receipt.JournalEntryId = entry.Id;
        await _uow.Receipts.AddAsync(receipt);
        await _uow.SaveChangesAsync();
        return _mapper.Map<SettlementDto>(receipt);
    }

    public async Task<List<SettlementDto>> ListReceiptsAsync(Guid invoiceId)
    {
        await LoadInvoiceAsync(invoiceId);
        var receipts = await _uow.Receipts.ListAsync(r => r.InvoiceId == invoiceId);
        return receipts.OrderBy(r => r.ReceiptDate).Select(r => _mapper.Map<SettlementDto>(r)).ToList();
    }

    public async Task<AgingReportDto> GetAgingReportAsync(DateTime? asOf)
    {
        var date = (asOf ?? _clock.Today).Date;
        var invoices = await _uow.Invoices.ListAsync(i => i.Status == DocumentStatus.Approved, "Customer");
        return AgingReportBuilder.Build(
            invoices.Select(i => new AgingItem(i.CustomerId, i.Customer.Name, i.DueDate, i.Outstanding)), date);
    }

    private InvoiceDto ToDto(Invoice invoice)
    {
        var dto = _mapper.Map<InvoiceDto>(invoice);
        dto.Status = invoice.GetEffectiveStatus(_clock.Today);
        return dto;
    }

    private async Task<Customer> LoadCustomerAsync(Guid id) =>
        await _uow.Customers.GetByIdAsync(id) ?? throw new NotFoundException(nameof(Customer), id);

    private async Task<Invoice> LoadInvoiceAsync(Guid id) =>
        await _uow.Invoices.GetByIdAsync(id, "Customer") ?? throw new NotFoundException(nameof(Invoice), id);
}
