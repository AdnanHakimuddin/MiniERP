using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MiniERP.Application.Abstractions;
using MiniERP.Domain.Common;
using MiniERP.Domain.Entities;

namespace MiniERP.Infrastructure.Persistence;

public class ErpDbContext : DbContext
{
    private static readonly JsonSerializerOptions AuditJson = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false
    };
    private static readonly HashSet<string> Redacted = new() { "PasswordHash", "TokenHash", "ReplacedByTokenHash" };
    private static readonly HashSet<string> NoiseColumns = new() { "UpdatedAtUtc", "CreatedAtUtc" };

    private readonly ICurrentUser? _currentUser;
    private readonly IDateTimeProvider? _clock;

    public ErpDbContext(DbContextOptions<ErpDbContext> options, ICurrentUser? currentUser = null, IDateTimeProvider? clock = null)
        : base(options)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Vendor> Vendors => Set<Vendor>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Bill> Bills => Set<Bill>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<JournalEntry>(e =>
        {
            e.HasIndex(x => x.EntryNumber).IsUnique();
            e.HasIndex(x => x.Date);
            e.Property(x => x.EntryNumber).HasMaxLength(40).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.Lines).WithOne(l => l.JournalEntry).HasForeignKey(l => l.JournalEntryId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Navigation(x => x.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        b.Entity<JournalLine>(e =>
        {
            e.Property(x => x.Memo).HasMaxLength(250);
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.AccountId);
        });

        b.Entity<Vendor>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
        });

        b.Entity<Customer>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
        });

        b.Entity<Bill>(e =>
        {
            e.HasIndex(x => new { x.VendorId, x.Number }).IsUnique();
            e.HasIndex(x => x.DueDate);
            e.Property(x => x.Number).HasMaxLength(40).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Vendor).WithMany().HasForeignKey(x => x.VendorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.ExpenseAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Payments).WithOne(p => p.Bill).HasForeignKey(p => p.BillId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Invoice>(e =>
        {
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.DueDate);
            e.Property(x => x.Number).HasMaxLength(40).IsRequired();
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.RevenueAccountId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Receipts).WithOne(r => r.Invoice).HasForeignKey(r => r.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payment>(e => e.Property(x => x.Reference).HasMaxLength(100));
        b.Entity<Receipt>(e => e.Property(x => x.Reference).HasMaxLength(100));

        b.Entity<AppUser>(e =>
        {
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Username).HasMaxLength(50).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.TimestampUtc);
            e.HasIndex(x => new { x.EntityName, x.EntityId });
            e.Property(x => x.UserName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Action).HasMaxLength(20).IsRequired();
            e.Property(x => x.EntityName).HasMaxLength(100).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(64).IsRequired();
        });

        // Money: DECIMAL(18,2). SQLite has no decimal type (it cannot ORDER BY or compare decimals
        // reliably), so for the test provider decimals are stored as REAL.
        var useSqlite = Database.IsSqlite();
        foreach (var entityType in b.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties().Where(p => p.ClrType == typeof(decimal)))
            {
                property.SetPrecision(18);
                property.SetScale(2);
                if (useSqlite)
                    b.Entity(entityType.ClrType).Property(property.Name).HasConversion<double>();
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAndAudit();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAndAudit();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Sets timestamps and writes an audit row (who / what / when) for every changed entity.</summary>
    private void StampAndAudit()
    {
        var now = _clock?.UtcNow ?? DateTime.UtcNow;
        var user = _currentUser?.UserName ?? "system";

        var entries = ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in entries)
        {
            if (entry.State == EntityState.Added) entry.Entity.CreatedAtUtc = now;
            if (entry.State == EntityState.Modified) entry.Entity.UpdatedAtUtc = now;

            if (entry.Entity is AuditLog or RefreshToken or JournalLine) continue;

            var changes = BuildChanges(entry);
            if (entry.State == EntityState.Modified && changes == null) continue;

            AuditLogs.Add(new AuditLog
            {
                CreatedAtUtc = now,
                TimestampUtc = now,
                UserName = user,
                Action = entry.State.ToString(),
                EntityName = entry.Entity.GetType().Name,
                EntityId = entry.Entity.Id.ToString(),
                Changes = changes
            });
        }
    }

    private static string? BuildChanges(EntityEntry entry)
    {
        var values = new Dictionary<string, object?>();
        foreach (var p in entry.Properties)
        {
            var name = p.Metadata.Name;
            if (NoiseColumns.Contains(name)) continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    values[name] = Redacted.Contains(name) ? "[redacted]" : p.CurrentValue;
                    break;
                case EntityState.Deleted:
                    values[name] = Redacted.Contains(name) ? "[redacted]" : p.OriginalValue;
                    break;
                case EntityState.Modified when p.IsModified && !Equals(p.OriginalValue, p.CurrentValue):
                    values[name] = Redacted.Contains(name)
                        ? "[redacted]"
                        : new Dictionary<string, object?> { ["old"] = p.OriginalValue, ["new"] = p.CurrentValue };
                    break;
            }
        }
        return values.Count == 0 ? null : JsonSerializer.Serialize(values, AuditJson);
    }
}
