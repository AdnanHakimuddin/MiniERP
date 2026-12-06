using AutoMapper;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;

namespace MiniERP.Application.Mapping;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Account, AccountDto>();
        CreateMap<Vendor, PartyDto>();
        CreateMap<Customer, PartyDto>();
        CreateMap<AppUser, UserDto>();
        CreateMap<AuditLog, AuditLogDto>();

        CreateMap<JournalLine, JournalLineDto>()
            .ForMember(d => d.AccountCode, o => o.MapFrom(s => s.Account.Code))
            .ForMember(d => d.AccountName, o => o.MapFrom(s => s.Account.Name));
        CreateMap<JournalEntry, JournalEntryDto>()
            .ForMember(d => d.Lines, o => o.MapFrom(s => s.Lines));

        CreateMap<Bill, BillDto>().ForMember(d => d.VendorName, o => o.MapFrom(s => s.Vendor.Name));
        CreateMap<Invoice, InvoiceDto>().ForMember(d => d.CustomerName, o => o.MapFrom(s => s.Customer.Name));

        CreateMap<Payment, SettlementDto>().ForMember(d => d.Date, o => o.MapFrom(s => s.PaymentDate));
        CreateMap<Receipt, SettlementDto>().ForMember(d => d.Date, o => o.MapFrom(s => s.ReceiptDate));
    }
}
