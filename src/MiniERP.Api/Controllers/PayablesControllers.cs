using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>Accounts payable vendors.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/vendors")]
public class VendorsController : ApiControllerBase
{
    private readonly IPayablesService _payables;
    public VendorsController(IPayablesService payables) => _payables = payables;

    /// <summary>Lists vendors.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PartyDto>>> List([FromQuery] PartyQuery query) =>
        Ok(await _payables.ListVendorsAsync(query));

    /// <summary>Gets a vendor.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PartyDto>> Get(Guid id) => Ok(await _payables.GetVendorAsync(id));

    /// <summary>Creates a vendor.</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<PartyDto>> Create([FromBody] CreatePartyRequest request)
    {
        var vendor = await _payables.CreateVendorAsync(request);
        return Created($"{Request.Path}/{vendor.Id}", vendor);
    }

    /// <summary>Updates a vendor.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<PartyDto>> Update(Guid id, [FromBody] UpdatePartyRequest request) =>
        Ok(await _payables.UpdateVendorAsync(id, request));
}

/// <summary>Vendor bills, payments and the payables aging report.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/bills")]
public class BillsController : ApiControllerBase
{
    private readonly IPayablesService _payables;
    public BillsController(IPayablesService payables) => _payables = payables;

    /// <summary>Lists bills. Status=Overdue returns approved bills past their due date.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<BillDto>>> List([FromQuery] DocumentQuery query) =>
        Ok(await _payables.ListBillsAsync(query));

    /// <summary>Gets a bill.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<BillDto>> Get(Guid id) => Ok(await _payables.GetBillAsync(id));

    /// <summary>Creates a bill in Draft status (no ledger impact yet).</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<BillDto>> Create([FromBody] CreateBillRequest request)
    {
        var bill = await _payables.CreateBillAsync(request);
        return Created($"{Request.Path}/{bill.Id}", bill);
    }

    /// <summary>Approves a draft bill and posts Dr Expense / Cr Accounts Payable.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<BillDto>> Approve(Guid id) => Ok(await _payables.ApproveBillAsync(id));

    /// <summary>Records a payment against an approved bill and posts Dr Accounts Payable / Cr Cash.</summary>
    [HttpPost("{id:guid}/payments")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<SettlementDto>> Pay(Guid id, [FromBody] CreateSettlementRequest request)
    {
        var payment = await _payables.PayBillAsync(id, request);
        return Created($"{Request.Path}/{payment.Id}", payment);
    }

    /// <summary>Lists the payments made against a bill.</summary>
    [HttpGet("{id:guid}/payments")]
    public async Task<ActionResult<List<SettlementDto>>> Payments(Guid id) => Ok(await _payables.ListPaymentsAsync(id));

    /// <summary>Payables aging by vendor: 0-30, 31-60, 61-90, 90+ days past due.</summary>
    [HttpGet("~/api/v{version:apiVersion}/payables/aging")]
    public async Task<ActionResult<AgingReportDto>> Aging([FromQuery] DateTime? asOf) =>
        Ok(await _payables.GetAgingReportAsync(asOf));
}
