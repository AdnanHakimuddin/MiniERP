using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Services;

namespace MiniERP.Api.Controllers;

/// <summary>Who changed what and when. Admin only.</summary>
[ApiVersion("1.0")]
[ApiVersion("2.0")]
[Route("api/v{version:apiVersion}/audit-logs")]
[Authorize(Roles = AppRoles.Admin)]
public class AuditLogsController : ApiControllerBase
{
    private readonly IAuditService _audit;
    public AuditLogsController(IAuditService audit) => _audit = audit;

    /// <summary>Lists audit entries, newest first, filterable by entity, user and date range.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> List([FromQuery] AuditQuery query) =>
        Ok(await _audit.ListAsync(query));
}
