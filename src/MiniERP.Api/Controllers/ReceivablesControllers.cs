using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>Accounts receivable customers.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/customers")]
public class CustomersController : ApiControllerBase
{
    private readonly IReceivablesService _receivables;
    public CustomersController(IReceivablesService receivables) => _receivables = receivables;

    /// <summary>Lists customers.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<PartyDto>>> List([FromQuery] PartyQuery query) =>
        Ok(await _receivables.ListCustomersAsync(query));

    /// <summary>Gets a customer.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PartyDto>> Get(Guid id) => Ok(await _receivables.GetCustomerAsync(id));

    /// <summary>Creates a customer.</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<PartyDto>> Create([FromBody] CreatePartyRequest request)
    {
        var customer = await _receivables.CreateCustomerAsync(request);
        return Created($"{Request.Path}/{customer.Id}", customer);
    }

    /// <summary>Updates a customer.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<PartyDto>> Update(Guid id, [FromBody] UpdatePartyRequest request) =>
        Ok(await _receivables.UpdateCustomerAsync(id, request));
}

/// <summary>Customer invoices, receipts and the receivables aging report.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/invoices")]
public class InvoicesController : ApiControllerBase
{
    private readonly IReceivablesService _receivables;
    public InvoicesController(IReceivablesService receivables) => _receivables = receivables;

    /// <summary>Lists invoices. Status=Overdue returns approved invoices past their due date.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<InvoiceDto>>> List([FromQuery] DocumentQuery query) =>
        Ok(await _receivables.ListInvoicesAsync(query));

    /// <summary>Gets an invoice.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<InvoiceDto>> Get(Guid id) => Ok(await _receivables.GetInvoiceAsync(id));

    /// <summary>Creates an invoice in Draft status (no ledger impact yet).</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<InvoiceDto>> Create([FromBody] CreateInvoiceRequest request)
    {
        var invoice = await _receivables.CreateInvoiceAsync(request);
        return Created($"{Request.Path}/{invoice.Id}", invoice);
    }

    /// <summary>Approves a draft invoice and posts Dr Accounts Receivable / Cr Revenue.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<InvoiceDto>> Approve(Guid id) => Ok(await _receivables.ApproveInvoiceAsync(id));

    /// <summary>Records a customer receipt and posts Dr Cash / Cr Accounts Receivable.</summary>
    [HttpPost("{id:guid}/receipts")]
    [Authorize(Roles = AppRoles.Writers)]
    public async Task<ActionResult<SettlementDto>> Receive(Guid id, [FromBody] CreateSettlementRequest request)
    {
        var receipt = await _receivables.ReceivePaymentAsync(id, request);
        return Created($"{Request.Path}/{receipt.Id}", receipt);
    }

    /// <summary>Lists the receipts recorded against an invoice.</summary>
    [HttpGet("{id:guid}/receipts")]
    public async Task<ActionResult<List<SettlementDto>>> Receipts(Guid id) => Ok(await _receivables.ListReceiptsAsync(id));

    /// <summary>Receivables aging by customer: 0-30, 31-60, 61-90, 90+ days past due.</summary>
    [HttpGet("~/api/v{version:apiVersion}/receivables/aging")]
    public async Task<ActionResult<AgingReportDto>> Aging([FromQuery] DateTime? asOf) =>
        Ok(await _receivables.GetAgingReportAsync(asOf));
}
