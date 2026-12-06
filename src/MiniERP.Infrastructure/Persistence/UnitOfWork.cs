using MiniERP.Application.Abstractions;
using MiniERP.Domain.Entities;

namespace MiniERP.Infrastructure.Persistence;

public class UnitOfWork : IUnitOfWork
{
    private readonly ErpDbContext _db;

    public UnitOfWork(ErpDbContext db)
    {
        _db = db;
        Accounts = new Repository<Account>(db);
        JournalEntries = new Repository<JournalEntry>(db);
        JournalLines = new Repository<JournalLine>(db);
        Vendors = new Repository<Vendor>(db);
        Customers = new Repository<Customer>(db);
        Bills = new Repository<Bill>(db);
        Invoices = new Repository<Invoice>(db);
        Payments = new Repository<Payment>(db);
        Receipts = new Repository<Receipt>(db);
        Users = new Repository<AppUser>(db);
        RefreshTokens = new Repository<RefreshToken>(db);
        AuditLogs = new Repository<AuditLog>(db);
    }

    public IRepository<Account> Accounts { get; }
    public IRepository<JournalEntry> JournalEntries { get; }
    public IRepository<JournalLine> JournalLines { get; }
    public IRepository<Vendor> Vendors { get; }
    public IRepository<Customer> Customers { get; }
    public IRepository<Bill> Bills { get; }
    public IRepository<Invoice> Invoices { get; }
    public IRepository<Payment> Payments { get; }
    public IRepository<Receipt> Receipts { get; }
    public IRepository<AppUser> Users { get; }
    public IRepository<RefreshToken> RefreshTokens { get; }
    public IRepository<AuditLog> AuditLogs { get; }

    public Task<int> SaveChangesAsync() => _db.SaveChangesAsync();
}
