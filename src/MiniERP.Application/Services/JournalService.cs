using System.Linq.Expressions;
using AutoMapper;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Application.Services;

public class JournalService : IJournalService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;
    private readonly IDateTimeProvider _clock;

    public JournalService(IUnitOfWork uow, IMapper mapper, IDateTimeProvider clock)
    {
        _uow = uow; _mapper = mapper; _clock = clock;
    }

    public async Task<JournalEntryDto> CreateAsync(CreateJournalEntryRequest request)
    {
        var ids = request.Lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await _uow.Accounts.ListAsync(a => ids.Contains(a.Id));

        foreach (var id in ids)
        {
            var account = accounts.FirstOrDefault(a => a.Id == id)
                          ?? throw new NotFoundException(nameof(Account), id);
            if (!account.IsActive)
                throw new DomainException($"Account {account.Code} is inactive and cannot be posted to.");
        }

        // JournalEntry.Create enforces the double-entry invariant (debits == credits).
        var entry = JournalEntry.Create(
            request.Date,
            request.Description,
            request.Lines.Select(l => new JournalLineInput(l.AccountId, l.Debit, l.Credit, l.Memo)));

        await _uow.JournalEntries.AddAsync(entry);
        await _uow.SaveChangesAsync();
        return await GetAsync(entry.Id);
    }

    public async Task<JournalEntryDto> GetAsync(Guid id)
    {
        var entry = await _uow.JournalEntries.FirstOrDefaultAsync(e => e.Id == id, "Lines.Account")
                    ?? throw new NotFoundException(nameof(JournalEntry), id);
        return _mapper.Map<JournalEntryDto>(entry);
    }

    public async Task<PagedResult<JournalEntryDto>> ListAsync(JournalEntryQuery query)
    {
        var filters = new List<Expression<Func<JournalEntry, bool>>>();
        if (query.From.HasValue) { var f = query.From.Value.Date; filters.Add(e => e.Date >= f); }
        if (query.To.HasValue) { var t = query.To.Value.Date; filters.Add(e => e.Date <= t); }
        if (query.Source.HasValue) { var s = query.Source.Value; filters.Add(e => e.Source == s); }
        if (query.AccountId.HasValue) { var a = query.AccountId.Value; filters.Add(e => e.Lines.Any(l => l.AccountId == a)); }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            filters.Add(e => e.Description.Contains(term) || e.EntryNumber.Contains(term));
        }
        var page = await _uow.JournalEntries.PageAsync(filters, query, "Date", "Lines.Account");
        return page.Map(e => _mapper.Map<JournalEntryDto>(e));
    }

    public async Task<AccountLedgerDto> GetAccountLedgerAsync(Guid accountId, DateTime? from, DateTime? to)
    {
        var account = await _uow.Accounts.GetByIdAsync(accountId)
                      ?? throw new NotFoundException(nameof(Account), accountId);

        var toDate = to?.Date ?? new DateTime(9999, 12, 31);
        var lines = await _uow.JournalLines.ListAsync(
            l => l.AccountId == accountId && l.JournalEntry.Date <= toDate,
            "JournalEntry");

        var ordered = lines.OrderBy(l => l.JournalEntry.Date).ThenBy(l => l.JournalEntry.CreatedAtUtc)
                           .ThenBy(l => l.JournalEntry.EntryNumber).ToList();

        var dto = new AccountLedgerDto
        {
            AccountId = account.Id,
            AccountCode = account.Code,
            AccountName = account.Name,
            AccountType = account.Type
        };

        decimal running = 0;
        foreach (var l in ordered)
        {
            running += account.NaturalAmount(l.Debit, l.Credit);
            if (from.HasValue && l.JournalEntry.Date < from.Value.Date)
            {
                dto.OpeningBalance = running;
                continue;
            }
            dto.Lines.Add(new LedgerLineDto
            {
                Date = l.JournalEntry.Date,
                EntryNumber = l.JournalEntry.EntryNumber,
                Description = l.JournalEntry.Description,
                Debit = l.Debit,
                Credit = l.Credit,
                RunningBalance = running
            });
        }
        dto.ClosingBalance = running;
        return dto;
    }

    public async Task<TrialBalanceDto> GetTrialBalanceAsync(DateTime? asOf)
    {
        var date = (asOf ?? _clock.Today).Date;
        var lines = await BuildTrialBalanceLinesAsync(date);
        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);
        return new TrialBalanceDto
        {
            AsOf = date,
            Lines = lines,
            TotalDebit = totalDebit,
            TotalCredit = totalCredit,
            IsBalanced = totalDebit == totalCredit
        };
    }

    public async Task<TrialBalanceV2Dto> GetTrialBalanceV2Async(DateTime? asOf)
    {
        var date = (asOf ?? _clock.Today).Date;
        var lines = await BuildTrialBalanceLinesAsync(date);
        var groups = lines.GroupBy(l => l.AccountType).OrderBy(g => g.Key)
            .Select(g => new TrialBalanceGroupDto
            {
                AccountType = g.Key,
                Lines = g.ToList(),
                TotalDebit = g.Sum(x => x.Debit),
                TotalCredit = g.Sum(x => x.Credit)
            }).ToList();
        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);
        return new TrialBalanceV2Dto
        {
            AsOf = date,
            Groups = groups,
            AccountCount = lines.Count,
            TotalDebit = totalDebit,
            TotalCredit = totalCredit,
            Difference = totalDebit - totalCredit,
            IsBalanced = totalDebit == totalCredit
        };
    }

    private async Task<List<TrialBalanceLineDto>> BuildTrialBalanceLinesAsync(DateTime asOf)
    {
        var lines = await _uow.JournalLines.ListAsync(l => l.JournalEntry.Date <= asOf, "Account");
        // Group by id: no-tracking queries materialise a separate Account instance per row.
        return lines.GroupBy(l => l.AccountId)
            .Select(g =>
            {
                var account = g.First().Account;
                var net = g.Sum(l => l.Debit) - g.Sum(l => l.Credit);
                return new TrialBalanceLineDto
                {
                    AccountId = account.Id,
                    AccountCode = account.Code,
                    AccountName = account.Name,
                    AccountType = account.Type,
                    Debit = net > 0 ? net : 0,
                    Credit = net < 0 ? -net : 0
                };
            })
            .OrderBy(l => l.AccountCode)
            .ToList();
    }
}
