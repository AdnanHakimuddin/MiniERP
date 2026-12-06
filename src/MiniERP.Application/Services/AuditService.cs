using System.Linq.Expressions;
using AutoMapper;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Domain.Entities;

namespace MiniERP.Application.Services;

public class AuditService : IAuditService
{
    private readonly IUnitOfWork _uow;
    private readonly IMapper _mapper;

    public AuditService(IUnitOfWork uow, IMapper mapper) { _uow = uow; _mapper = mapper; }

    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditQuery query)
    {
        var filters = new List<Expression<Func<AuditLog, bool>>>();
        if (!string.IsNullOrWhiteSpace(query.EntityName)) { var e = query.EntityName.Trim(); filters.Add(a => a.EntityName == e); }
        if (!string.IsNullOrWhiteSpace(query.EntityId)) { var id = query.EntityId.Trim(); filters.Add(a => a.EntityId == id); }
        if (!string.IsNullOrWhiteSpace(query.UserName)) { var u = query.UserName.Trim(); filters.Add(a => a.UserName == u); }
        if (query.From.HasValue) { var f = query.From.Value; filters.Add(a => a.TimestampUtc >= f); }
        if (query.To.HasValue) { var t = query.To.Value; filters.Add(a => a.TimestampUtc <= t); }

        // Newest first unless the caller sorts explicitly.
        if (string.IsNullOrWhiteSpace(query.SortBy)) { query.SortBy = "TimestampUtc"; query.Descending = true; }

        var page = await _uow.AuditLogs.PageAsync(filters, query, "TimestampUtc");
        return page.Map(a => _mapper.Map<AuditLogDto>(a));
    }
}
