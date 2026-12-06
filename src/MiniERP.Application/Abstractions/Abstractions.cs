using System.Linq.Expressions;
using MiniERP.Application.Common;
using MiniERP.Domain.Common;
using MiniERP.Domain.Entities;

namespace MiniERP.Application.Abstractions;

public interface IRepository<T> where T : BaseEntity
{
    /// <summary>Loads a tracked entity (for updates). Includes are navigation paths such as "Lines.Account".</summary>
    Task<T?> GetByIdAsync(Guid id, params string[] includes);
    Task<T?> FirstOrDefaultAsync(Expression<Func<T, bool>> predicate, params string[] includes);
    /// <summary>Read-only (no-tracking) list.</summary>
    Task<List<T>> ListAsync(Expression<Func<T, bool>>? predicate = null, params string[] includes);
    Task<PagedResult<T>> PageAsync(IReadOnlyCollection<Expression<Func<T, bool>>> filters, PageQuery query, string defaultSort, params string[] includes);
    Task<bool> AnyAsync(Expression<Func<T, bool>> predicate);
    Task AddAsync(T entity);
    void Remove(T entity);
}

public interface IUnitOfWork
{
    IRepository<Account> Accounts { get; }
    IRepository<JournalEntry> JournalEntries { get; }
    IRepository<JournalLine> JournalLines { get; }
    IRepository<Vendor> Vendors { get; }
    IRepository<Customer> Customers { get; }
    IRepository<Bill> Bills { get; }
    IRepository<Invoice> Invoices { get; }
    IRepository<Payment> Payments { get; }
    IRepository<Receipt> Receipts { get; }
    IRepository<AppUser> Users { get; }
    IRepository<RefreshToken> RefreshTokens { get; }
    IRepository<AuditLog> AuditLogs { get; }

    /// <summary>Persists all pending changes in a single transaction.</summary>
    Task<int> SaveChangesAsync();
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
    DateTime Today { get; }
}

public interface ICurrentUser
{
    string UserName { get; }
}

public interface ITokenService
{
    TimeSpan RefreshTokenLifetime { get; }
    string CreateAccessToken(AppUser user, out DateTime expiresAtUtc);
    string GenerateRefreshToken();
    string HashToken(string token);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}
