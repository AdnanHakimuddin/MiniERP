using Microsoft.EntityFrameworkCore;
using MiniERP.Application.Abstractions;
using MiniERP.Application.Posting;
using MiniERP.Domain.Accounting;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Infrastructure.Persistence;

namespace MiniERP.Infrastructure.Seed;

/// <summary>
/// Loads fictional demo data only: 3 vendors, 3 customers and 20 transactions
/// (6 bills, 6 invoices, 4 bill payments, 2 receipts, 2 manual journals).
/// All names, e-mail addresses (example.com) and passwords are made up for demonstration.
/// </summary>
public static class DataSeeder
{
    public const string AdminPassword = "Admin#Demo123";
    public const string AccountantPassword = "Account#Demo123";
    public const string ViewerPassword = "Viewer#Demo123";

    public static async Task SeedAsync(ErpDbContext db, IPasswordHasher hasher, DateTime today)
    {
        if (await db.Accounts.AnyAsync()) return;
        today = today.Date;

        // ----- Chart of accounts -----
        var accounts = new[]
        {
            Acct("1000", "Cash at Bank", AccountType.Asset),
            Acct("1100", "Accounts Receivable", AccountType.Asset),
            Acct("1500", "Office Equipment", AccountType.Asset),
            Acct("2000", "Accounts Payable", AccountType.Liability),
            Acct("2100", "Accrued Expenses", AccountType.Liability),
            Acct("3000", "Owner's Capital", AccountType.Equity),
            Acct("3100", "Retained Earnings", AccountType.Equity),
            Acct("4000", "Sales Revenue", AccountType.Revenue),
            Acct("4100", "Consulting Revenue", AccountType.Revenue),
            Acct("5000", "Operating Expenses", AccountType.Expense),
            Acct("5100", "Rent Expense", AccountType.Expense),
            Acct("5200", "Software and Hosting", AccountType.Expense),
        };
        db.Accounts.AddRange(accounts);
        var id = accounts.ToDictionary(a => a.Code, a => a.Id);
        Guid cash = id[SystemAccounts.Cash], ap = id[SystemAccounts.AccountsPayable], ar = id[SystemAccounts.AccountsReceivable];

        // ----- Users -----
        db.Users.AddRange(
            new AppUser { Username = "admin", Email = "admin@minierp.example.com", Role = UserRole.Admin, PasswordHash = hasher.Hash(AdminPassword) },
            new AppUser { Username = "accountant", Email = "accountant@minierp.example.com", Role = UserRole.Accountant, PasswordHash = hasher.Hash(AccountantPassword) },
            new AppUser { Username = "viewer", Email = "viewer@minierp.example.com", Role = UserRole.Viewer, PasswordHash = hasher.Hash(ViewerPassword) });

        // ----- Vendors and customers -----
        var alder = new Vendor { Name = "Alder Stationery Ltd", Email = "billing@alder-stationery.example.com", Phone = "+1-555-0101" };
        var bluepeak = new Vendor { Name = "Bluepeak Logistics", Email = "accounts@bluepeak.example.com", Phone = "+1-555-0102" };
        var cedar = new Vendor { Name = "Cedar Cloud Hosting", Email = "finance@cedarcloud.example.com", Phone = "+1-555-0103" };
        db.Vendors.AddRange(alder, bluepeak, cedar);

        var dunmore = new Customer { Name = "Dunmore Retail Group", Email = "ap@dunmore.example.com", Phone = "+1-555-0201" };
        var eastfield = new Customer { Name = "Eastfield Clinics", Email = "payables@eastfield.example.com", Phone = "+1-555-0202" };
        var fairway = new Customer { Name = "Fairway Studios", Email = "finance@fairway.example.com", Phone = "+1-555-0203" };
        db.Customers.AddRange(dunmore, eastfield, fairway);

        void Post(JournalEntry je) => db.JournalEntries.Add(je);

        // ----- 2 manual journals -----
        Post(JournalEntry.Create(today.AddDays(-160), "Owner capital contribution",
            new[] { new JournalLineInput(cash, 50000m, 0), new JournalLineInput(id["3000"], 0, 50000m) }));
        Post(JournalEntry.Create(today.AddDays(-150), "Purchase of office equipment",
            new[] { new JournalLineInput(id["1500"], 8000m, 0), new JournalLineInput(cash, 0, 8000m) }));

        // ----- 6 bills -----
        Bill NewBill(Vendor v, string no, decimal amt, int issue, int due, string desc, string expense)
        {
            var b = new Bill
            {
                VendorId = v.Id, Number = no, Amount = amt, Description = desc,
                IssueDate = today.AddDays(issue), DueDate = today.AddDays(due), ExpenseAccountId = id[expense]
            };
            db.Bills.Add(b);
            return b;
        }
        void ApproveBill(Bill b)
        {
            b.Approve();
            var je = PostingRules.ForBillApproval(b, b.ExpenseAccountId!.Value, ap);
            b.JournalEntryId = je.Id;
            Post(je);
        }
        void PayBill(Bill b, decimal amt, int dayOffset, string reference)
        {
            b.ApplyPayment(amt);
            var p = new Payment { BillId = b.Id, PaymentDate = today.AddDays(dayOffset), Amount = amt, Reference = reference };
            var je = PostingRules.ForBillPayment(b, p, ap, cash);
            p.JournalEntryId = je.Id;
            db.Payments.Add(p);
            Post(je);
        }

        var b1 = NewBill(alder, "ALD-1001", 1250.00m, -100, -70, "Office stationery order", "5000");
        var b2 = NewBill(bluepeak, "BLP-2001", 3400.50m, -80, -50, "Freight and delivery services", "5000");
        var b3 = NewBill(cedar, "CED-3001", 780.00m, -70, -40, "Cloud hosting - quarter", "5200");
        var b4 = NewBill(alder, "ALD-1002", 2150.00m, -40, -10, "Printer and supplies", "5000");
        var b5 = NewBill(bluepeak, "BLP-2002", 960.25m, -20, 10, "Courier services", "5000");
        var b6 = NewBill(cedar, "CED-3002", 1500.00m, -5, 25, "Annual domain and SSL", "5200");
        foreach (var b in new[] { b1, b2, b3, b4, b5 }) ApproveBill(b);
        PayBill(b1, 1250.00m, -65, "TRF-0001");   // fully paid
        PayBill(b2, 1000.00m, -30, "TRF-0002");   // partial
        PayBill(b3, 300.00m, -35, "TRF-0003");    // partial
        PayBill(b4, 1000.00m, -5, "TRF-0004");    // partial
        // b6 stays Draft

        // ----- 6 invoices -----
        Invoice NewInvoice(Customer c, string no, decimal amt, int issue, int due, string desc, string revenue)
        {
            var i = new Invoice
            {
                CustomerId = c.Id, Number = no, Amount = amt, Description = desc,
                IssueDate = today.AddDays(issue), DueDate = today.AddDays(due), RevenueAccountId = id[revenue]
            };
            db.Invoices.Add(i);
            return i;
        }
        void ApproveInvoice(Invoice i)
        {
            i.Approve();
            var je = PostingRules.ForInvoiceApproval(i, ar, i.RevenueAccountId!.Value);
            i.JournalEntryId = je.Id;
            Post(je);
        }
        void Receive(Invoice i, decimal amt, int dayOffset, string reference)
        {
            i.ApplyReceipt(amt);
            var r = new Receipt { InvoiceId = i.Id, ReceiptDate = today.AddDays(dayOffset), Amount = amt, Reference = reference };
            var je = PostingRules.ForReceipt(i, r, ar, cash);
            r.JournalEntryId = je.Id;
            db.Receipts.Add(r);
            Post(je);
        }

        var i1 = NewInvoice(dunmore, "INV-0001", 5200.00m, -110, -80, "Product shipment Q3", "4000");
        var i2 = NewInvoice(eastfield, "INV-0002", 3750.00m, -95, -65, "Consulting retainer", "4100");
        var i3 = NewInvoice(fairway, "INV-0003", 4100.00m, -130, -100, "Workshop series", "4100");
        var i4 = NewInvoice(dunmore, "INV-0004", 2800.00m, -50, -20, "Product shipment Q4", "4000");
        var i5 = NewInvoice(eastfield, "INV-0005", 1950.50m, -15, 15, "Advisory hours", "4100");
        var i6 = NewInvoice(fairway, "INV-0006", 3300.00m, -3, 27, "Consulting project", "4100");
        foreach (var i in new[] { i1, i2, i3, i4, i5 }) ApproveInvoice(i);
        Receive(i1, 5200.00m, -75, "RCPT-0001");  // fully received
        Receive(i2, 1500.00m, -20, "RCPT-0002");  // partial
        // i6 stays Draft

        await db.SaveChangesAsync();
    }

    private static Account Acct(string code, string name, AccountType type) =>
        new() { Code = code, Name = name, Type = type };
}
