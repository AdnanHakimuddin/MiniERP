using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>Chart of accounts.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/accounts")]
public class AccountsController : ApiControllerBase
{
    private readonly IAccountService _accounts;
    public AccountsController(IAccountService accounts) => _accounts = accounts;

    /// <summary>Lists accounts with filtering (type, active, search), sorting and paging.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AccountDto>>> List([FromQuery] AccountQuery query) =>
        Ok(await _accounts.ListAsync(query));

    /// <summary>Gets one account.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AccountDto>> Get(Guid id) => Ok(await _accounts.GetAsync(id));

    /// <summary>Creates an account.</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<AccountDto>> Create([FromBody] CreateAccountRequest request)
    {
        var account = await _accounts.CreateAsync(request);
        return Created($"{Request.Path}/{account.Id}", account);
    }

    /// <summary>Updates an account's name, description and active flag.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<AccountDto>> Update(Guid id, [FromBody] UpdateAccountRequest request) =>
        Ok(await _accounts.UpdateAsync(id, request));

    /// <summary>Deletes an account that has no postings.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(Guid id)
    {
        await _accounts.DeleteAsync(id);
        return NoContent();
    }
}
