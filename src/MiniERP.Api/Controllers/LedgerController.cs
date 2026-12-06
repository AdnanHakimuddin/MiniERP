using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>General ledger: journal entries, account ledgers and the trial balance.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}")]
public class LedgerController : ApiControllerBase
{
    private readonly IJournalService _journal;
    public LedgerController(IJournalService journal) => _journal = journal;

    /// <summary>Lists journal entries (filter by date range, account, source; sort; page).</summary>
    [HttpGet("journal-entries")]
    public async Task<ActionResult<PagedResult<JournalEntryDto>>> ListEntries([FromQuery] JournalEntryQuery query) =>
        Ok(await _journal.ListAsync(query));

    /// <summary>Gets a journal entry with its lines.</summary>
    [HttpGet("journal-entries/{id:guid}")]
    public async Task<ActionResult<JournalEntryDto>> GetEntry(Guid id) => Ok(await _journal.GetAsync(id));

    /// <summary>
    /// Posts a manual journal entry. Total debits must equal total credits; otherwise the
    /// request is rejected with 422 and nothing is saved.
    /// </summary>
    [HttpPost("journal-entries")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<JournalEntryDto>> CreateEntry([FromBody] CreateJournalEntryRequest request)
    {
        var entry = await _journal.CreateAsync(request);
        return Created($"{Request.Path}/{entry.Id}", entry);
    }

    /// <summary>Account ledger with a running balance (in the account's natural direction).</summary>
    [HttpGet("ledger/accounts/{accountId:guid}")]
    public async Task<ActionResult<AccountLedgerDto>> AccountLedger(
        Guid accountId, [FromQuery] DateTime? from, [FromQuery] DateTime? to) =>
        Ok(await _journal.GetAccountLedgerAsync(accountId, from, to));

    /// <summary>Trial balance (v1): a flat list of accounts with debit and credit columns.</summary>
    [HttpGet("ledger/trial-balance")]
    [MapToApiVersion("1.0")]
    public async Task<ActionResult<TrialBalanceDto>> TrialBalanceV1([FromQuery] DateTime? asOf) =>
        Ok(await _journal.GetTrialBalanceAsync(asOf));

    /// <summary>Trial balance (v2): grouped by account type, with subtotals, account count and difference.</summary>
    [HttpGet("ledger/trial-balance")]
    [MapToApiVersion("2.0")]
    public async Task<ActionResult<TrialBalanceV2Dto>> TrialBalanceV2([FromQuery] DateTime? asOf) =>
        Ok(await _journal.GetTrialBalanceV2Async(asOf));
}
