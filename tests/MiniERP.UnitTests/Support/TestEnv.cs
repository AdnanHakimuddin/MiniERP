using AutoMapper;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Dtos;
using MiniERP.Application.Mapping;
using MiniERP.Application.Posting;
using MiniERP.Application.Services;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Infrastructure.Persistence;

namespace MiniERP.UnitTests.Support;

/// <summary>
/// A fresh in-memory SQLite database per test, wired to the real DbContext, repositories and
/// services, with a fixed clock and a fixed current user (both mocked with Moq).
/// </summary>
public sealed class TestEnv : IDisposable
{
    private readonly SqliteConnection _connection;

    public TestEnv(DateTime? today = null, string user = "tester")
    {
        Today = (today ?? new DateTime(2026, 6, 30)).Date;

        Clock = new Mock<IDateTimeProvider>();
        Clock.SetupGet(c => c.Today).Returns(Today);
        Clock.SetupGet(c => c.UtcNow).Returns(Today.AddHours(12));

        CurrentUser = new Mock<ICurrentUser>();
        CurrentUser.SetupGet(u => u.UserName).Returns(user);

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseSqlite(_connection).Options;
        Db = new ErpDbContext(options, CurrentUser.Object, Clock.Object);
        Db.Database.EnsureCreated();

        Uow = new UnitOfWork(Db);
        Mapper = new MapperConfiguration(c => c.AddProfile<MappingProfile>(), NullLoggerFactory.Instance).CreateMapper();
    }

    public DateTime Today { get; }
    public Mock<IDateTimeProvider> Clock { get; }
    public Mock<ICurrentUser> CurrentUser { get; }
    public ErpDbContext Db { get; }
    public IUnitOfWork Uow { get; }
    public IMapper Mapper { get; }

    public AccountService Accounts => new(Uow, Mapper);
    public JournalService Journal => new(Uow, Mapper, Clock.Object);
    public PostingService Posting => new(Uow);
    public PayablesService Payables => new(Uow, Mapper, Posting, Clock.Object);
    public ReceivablesService Receivables => new(Uow, Mapper, Posting, Clock.Object);
    public AuditService Audit => new(Uow, Mapper);

    /// <summary>Creates the accounts the posting rules need, keyed by code.</summary>
    public async Task<Dictionary<string, Guid>> SeedChartAsync()
    {
        var accounts = new[]
        {
            New("1000", "Cash", AccountType.Asset),
            New("1100", "Accounts Receivable", AccountType.Asset),
            New("2000", "Accounts Payable", AccountType.Liability),
            New("3000", "Owner Equity", AccountType.Equity),
            New("4000", "Sales Revenue", AccountType.Revenue),
            New("5000", "Operating Expenses", AccountType.Expense),
            New("5100", "Rent Expense", AccountType.Expense),
        };
        Db.Accounts.AddRange(accounts);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return accounts.ToDictionary(a => a.Code, a => a.Id);
    }

    public async Task<JournalEntryDto> PostAsync(DateTime date, string description, params (Guid Account, decimal Debit, decimal Credit)[] lines) =>
        await Journal.CreateAsync(new CreateJournalEntryRequest
        {
            Date = date,
            Description = description,
            Lines = lines.Select(l => new JournalLineRequest { AccountId = l.Account, Debit = l.Debit, Credit = l.Credit }).ToList()
        });

    public async Task<PartyDto> AddVendorAsync(string name = "Test Vendor") =>
        await Payables.CreateVendorAsync(new CreatePartyRequest { Name = name });

    public async Task<PartyDto> AddCustomerAsync(string name = "Test Customer") =>
        await Receivables.CreateCustomerAsync(new CreatePartyRequest { Name = name });

    /// <summary>Creates and approves a bill whose due date is <paramref name="dueOffsetDays"/> from today.</summary>
    public async Task<BillDto> ApprovedBillAsync(Guid vendorId, string number, decimal amount, int dueOffsetDays)
    {
        var bill = await Payables.CreateBillAsync(new CreateBillRequest
        {
            VendorId = vendorId, Number = number, Amount = amount,
            IssueDate = Today.AddDays(dueOffsetDays - 30), DueDate = Today.AddDays(dueOffsetDays)
        });
        return await Payables.ApproveBillAsync(bill.Id);
    }

    public async Task<InvoiceDto> ApprovedInvoiceAsync(Guid customerId, string number, decimal amount, int dueOffsetDays)
    {
        var invoice = await Receivables.CreateInvoiceAsync(new CreateInvoiceRequest
        {
            CustomerId = customerId, Number = number, Amount = amount,
            IssueDate = Today.AddDays(dueOffsetDays - 30), DueDate = Today.AddDays(dueOffsetDays)
        });
        return await Receivables.ApproveInvoiceAsync(invoice.Id);
    }

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }

    private static Account New(string code, string name, AccountType type) => new() { Code = code, Name = name, Type = type };
}
