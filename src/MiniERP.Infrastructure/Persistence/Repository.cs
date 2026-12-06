using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Common;
using MiniERP.Domain.Common;

namespace MiniERP.Infrastructure.Persistence;

public class Repository<T> : IRepository<T> where T : BaseEntity
{
    private readonly ErpDbContext _db;
    public Repository(ErpDbContext db) => _db = db;

    public Task<T?> GetByIdAsync(Guid id, params string[] includes) =>
        FirstOrDefaultAsync(e => e.Id == id, includes);

    public async Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, params string[] includes) =>
        await Include(_db.Set<T>(), includes).FirstOrDefaultAsync(predicate);

    public async Task<List<T>> ListAsync(Expression<Func<T, bool>>? predicate = null, params string[] includes)
    {
        var query = Include(_db.Set<T>().AsNoTracking(), includes);
        if (predicate != null) query = query.Where(predicate);
        return await query.ToListAsync();
    }

    public async Task<PagedResult<T>> PageAsync(
        IReadOnlyCollection<Expression<Func<T, bool>>> filters, PageQuery query, string defaultSort, params string[] includes)
    {
        IQueryable<T> q = _db.Set<T>().AsNoTracking();
        foreach (var f in filters) q = q.Where(f);

        var total = await q.CountAsync();
        var items = await Include(q.ApplySort(query.SortBy, query.Descending, defaultSort), includes)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync();

        return new PagedResult<T> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
    }

    public Task<bool> AnyAsync(Expression<Func<T, bool>> predicate) => _db.Set<T>().AnyAsync(predicate);

    public async Task AddAsync(T entity) => await _db.Set<T>().AddAsync(entity);

    public void Remove(T entity) => _db.Set<T>().Remove(entity);

    private static IQueryable<T> Include(IQueryable<T> query, string[] includes)
    {
        foreach (var path in includes) query = query.Include(path);
        return query;
    }
}

internal static class QueryableSortExtensions
{
    /// <summary>
    /// Sorts by a property name taken from the client. Only mapped, writable, scalar properties are
    /// accepted (so callers cannot sort by navigations); anything else falls back to the default sort.
    /// Id is appended as a tie-breaker so paging is stable.
    /// </summary>
    public static IQueryable<T> ApplySort<T>(this IQueryable<T> source, string? sortBy, bool descending, string defaultSort)
        where T : BaseEntity
    {
        var property = Resolve<T>(sortBy) ?? Resolve<T>(defaultSort) ?? typeof(T).GetProperty(nameof(BaseEntity.Id))!;

        var parameter = Expression.Parameter(typeof(T), "x");
        var lambda = Expression.Lambda(Expression.Property(parameter, property), parameter);
        var method = descending ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy);

        var call = Expression.Call(typeof(Queryable), method, new[] { typeof(T), property.PropertyType },
            source.Expression, Expression.Quote(lambda));
        var ordered = (IOrderedQueryable<T>)source.Provider.CreateQuery<T>(call);
        return ordered.ThenBy(x => x.Id);
    }

    private static PropertyInfo? Resolve<T>(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var p = typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (p is null || !p.CanWrite) return null;
        var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
        var scalar = t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal)
                     || t == typeof(DateTime) || t == typeof(Guid);
        return scalar ? p : null;
    }
}
