using System.Linq.Expressions;
using AutoMapper;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Application.Services;

public class AccountService : IAccountService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;

    public AccountService(IUnitOfWork uow, IMapper mapper) { _uow = uow; _mapper = mapper; }

    public async Task<PagedResult<AccountDto>> ListAsync(AccountQuery query)
    {
        var filters = new List<Expression<Func<Account, bool>>>();
        if (query.Type.HasValue) { var t = query.Type.Value; filters.Add(a => a.Type == t); }
        if (query.IsActive.HasValue) { var v = query.IsActive.Value; filters.Add(a => a.IsActive == v); }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            filters.Add(a => a.Code.Contains(s) || a.Name.Contains(s));
        }
        var page = await _uow.Accounts.PageAsync(filters, query, "Code");
        return page.Map(a => _mapper.Map<AccountDto>(a));
    }

    public async Task<AccountDto> GetAsync(Guid id) => _mapper.Map<AccountDto>(await LoadAsync(id));

    public async Task<AccountDto> CreateAsync(CreateAccountRequest request)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (await _uow.Accounts.AnyAsync(a => a.Code == code))
            throw new ConflictException($"An account with code '{code}' already exists.");

        var account = new Account
        {
            Code = code,
            Name = request.Name.Trim(),
            Type = request.Type,
            Description = request.Description
        };
        await _uow.Accounts.AddAsync(account);
        await _uow.SaveChangesAsync();
        return _mapper.Map<AccountDto>(account);
    }

    public async Task<AccountDto> UpdateAsync(Guid id, UpdateAccountRequest request)
    {
        var account = await LoadAsync(id);
        account.Name = request.Name.Trim();
        account.Description = request.Description;
        account.IsActive = request.IsActive;
        await _uow.SaveChangesAsync();
        return _mapper.Map<AccountDto>(account);
    }

    public async Task DeleteAsync(Guid id)
    {
        var account = await LoadAsync(id);
        if (await _uow.JournalLines.AnyAsync(l => l.AccountId == id))
            throw new ConflictException("The account has postings and cannot be deleted; deactivate it instead.");
        _uow.Accounts.Remove(account);
        await _uow.SaveChangesAsync();
    }

    private async Task<Account> LoadAsync(Guid id) =>
        await _uow.Accounts.GetByIdAsync(id) ?? throw new NotFoundException(nameof(Account), id);
}
