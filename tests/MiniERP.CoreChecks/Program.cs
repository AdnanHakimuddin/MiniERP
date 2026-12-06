// Dependency-free checks of the rules that matter most: double entry, document lifecycle,
// posting rules, aging buckets and paging. Exit code 0 = all passed, 1 = something failed.
using MiniERP.Application.Common;
using MiniERP.Application.Dtos;
using MiniERP.Application.Posting;
using MiniERP.Application.Reports;
using MiniERP.Domain.Accounting;
using MiniERP.Domain.Entities;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

var pass = 0; var fail = 0;
void Check(string name, Func<bool> test)
{
    try { if (test()) pass++; else { fail++; Console.WriteLine($"FAIL  {name}"); } }
    catch (Exception e) { fail++; Console.WriteLine($"FAIL  {name} -> {e.GetType().Name}: {e.Message}"); }
}
bool Throws<T>(Action a) where T : Exception { try { a(); return false; } catch (T) { return true; } }

var today = new DateTime(2026, 6, 30);
var cash = Guid.NewGuid(); var equity = Guid.NewGuid(); var tax = Guid.NewGuid();
var expense = Guid.NewGuid(); var ap = Guid.NewGuid(); var ar = Guid.NewGuid(); var revenue = Guid.NewGuid();
JournalEntry Entry(params JournalLineInput[] lines) => JournalEntry.Create(today, "test", lines);
JournalLineInput Dr(Guid a, decimal v) => new(a, v, 0);
JournalLineInput Cr(Guid a, decimal v) => new(a, 0, v);

// ---------- Double entry ----------
Check("balanced entry", () => Entry(Dr(cash, 100m), Cr(equity, 100m)).TotalDebit == 100m);
Check("multi-line balanced", () => { var e = Entry(Dr(cash, 110m), Cr(equity, 100m), Cr(tax, 10m)); return e.TotalDebit == e.TotalCredit; });
Check("many lines balanced", () => Entry(Dr(cash, 1m), Dr(cash, 2m), Dr(cash, 3m), Cr(equity, 6m)).Lines.Count == 4);
foreach (var (d, c) in new[] { (10000, 9999), (10000, 10001), (1, 2), (50000, 50), (100, 0) })
    Check($"unbalanced {d}/{c} cents", () => Throws<UnbalancedJournalEntryException>(() =>
        Entry(Dr(cash, d / 100m), c == 0 ? Cr(equity, 0.01m) : Cr(equity, c / 100m))));
Check("unbalanced reports totals", () =>
{
    try { Entry(Dr(cash, 100m), Cr(equity, 99m)); return false; }
    catch (UnbalancedJournalEntryException e) { return e.TotalDebit == 100m && e.TotalCredit == 99m && e.Message.Contains("not balanced"); }
});
Check("multi-line unbalanced", () => Throws<UnbalancedJournalEntryException>(() => Entry(Dr(cash, 100m), Cr(equity, 60m), Cr(tax, 30m))));
Check("single line rejected", () => Throws<DomainException>(() => Entry(Dr(cash, 1m))));
Check("no lines rejected", () => Throws<DomainException>(() => Entry()));
Check("both sides on a line rejected", () => Throws<DomainException>(() => Entry(new JournalLineInput(cash, 5m, 5m), Cr(equity, 0.01m))));
Check("empty line rejected", () => Throws<DomainException>(() => Entry(new JournalLineInput(cash, 0, 0), Cr(equity, 1m))));
Check("negative rejected", () => Throws<DomainException>(() => Entry(Dr(cash, -1m), Cr(equity, -1m))));
Check("3 decimals rejected", () => Throws<DomainException>(() => Entry(Dr(cash, 1.005m), Cr(equity, 1.005m))));
Check("blank description rejected", () => Throws<DomainException>(() => JournalEntry.Create(today, " ", new[] { Dr(cash, 1m), Cr(equity, 1m) })));
Check("date normalised", () => JournalEntry.Create(today.AddHours(15), "t", new[] { Dr(cash, 1m), Cr(equity, 1m) }).Date == today);
Check("entry number format", () => Entry(Dr(cash, 1m), Cr(equity, 1m)).EntryNumber.StartsWith("JE-20260630-"));
Check("source recorded", () => { var id = Guid.NewGuid(); var e = JournalEntry.Create(today, "t", new[] { Dr(cash, 1m), Cr(equity, 1m) }, JournalSource.Bill, id); return e.Source == JournalSource.Bill && e.SourceId == id; });
Check("entry numbers unique", () => Enumerable.Range(0, 200).Select(_ => Entry(Dr(cash, 1m), Cr(equity, 1m)).EntryNumber).Distinct().Count() == 200);

// ---------- Accounts ----------
Check("debit-normal types", () => new[] { AccountType.Asset, AccountType.Expense }.All(t => new Account { Type = t }.IsDebitNormal));
Check("credit-normal types", () => new[] { AccountType.Liability, AccountType.Equity, AccountType.Revenue }.All(t => !new Account { Type = t }.IsDebitNormal));
Check("natural amount asset", () => new Account { Type = AccountType.Asset }.NaturalAmount(100m, 30m) == 70m);
Check("natural amount revenue", () => new Account { Type = AccountType.Revenue }.NaturalAmount(30m, 100m) == 70m);

// ---------- Document lifecycle ----------
Bill NewBill(decimal amount = 1000m, int dueIn = 15) => new() { Number = "B", Amount = amount, IssueDate = today.AddDays(-15), DueDate = today.AddDays(dueIn) };
Check("starts as draft", () => { var b = NewBill(); return b.Status == DocumentStatus.Draft && b.PaidAmount == 0 && b.Outstanding == 1000m; });
Check("approve", () => { var b = NewBill(); b.Approve(); return b.Status == DocumentStatus.Approved; });
Check("approve twice rejected", () => { var b = NewBill(); b.Approve(); return Throws<DomainException>(b.Approve); });
Check("approve zero amount rejected", () => Throws<DomainException>(NewBill(0).Approve));
Check("pay draft rejected", () => Throws<DomainException>(() => NewBill().ApplyPayment(1m)));
Check("partial payment", () => { var b = NewBill(); b.Approve(); b.ApplyPayment(400m); return b.Status == DocumentStatus.Approved && b.Outstanding == 600m; });
Check("two payments settle", () => { var b = NewBill(); b.Approve(); b.ApplyPayment(400m); b.ApplyPayment(600m); return b.Status == DocumentStatus.Paid && b.Outstanding == 0; });
Check("overpay rejected", () => { var b = NewBill(); b.Approve(); b.ApplyPayment(900m); return Throws<DomainException>(() => b.ApplyPayment(100.01m)); });
Check("pay after paid rejected", () => { var b = NewBill(); b.Approve(); b.ApplyPayment(1000m); return Throws<DomainException>(() => b.ApplyPayment(1m)); });
Check("zero payment rejected", () => { var b = NewBill(); b.Approve(); return Throws<DomainException>(() => b.ApplyPayment(0)); });
Check("negative payment rejected", () => { var b = NewBill(); b.Approve(); return Throws<DomainException>(() => b.ApplyPayment(-5m)); });
Check("3dp payment rejected", () => { var b = NewBill(); b.Approve(); return Throws<DomainException>(() => b.ApplyPayment(1.005m)); });
Check("overdue when past due", () => { var b = NewBill(dueIn: -1); b.Approve(); return b.GetEffectiveStatus(today) == DocumentStatus.Overdue; });
Check("not overdue when due today", () => { var b = NewBill(dueIn: 0); b.Approve(); return b.GetEffectiveStatus(today) == DocumentStatus.Approved; });
Check("paid never overdue", () => { var b = NewBill(dueIn: -30); b.Approve(); b.ApplyPayment(1000m); return b.GetEffectiveStatus(today) == DocumentStatus.Paid; });
Check("draft never overdue", () => NewBill(dueIn: -30).GetEffectiveStatus(today) == DocumentStatus.Draft);
Check("invoice lifecycle", () => { var i = new Invoice { Number = "I", Amount = 1000m }; i.Approve(); i.ApplyReceipt(250m); var mid = i.Status; i.ApplyReceipt(750m); return mid == DocumentStatus.Approved && i.Status == DocumentStatus.Paid; });
Check("invoice over-receipt rejected", () => { var i = new Invoice { Number = "I", Amount = 500m }; i.Approve(); return Throws<DomainException>(() => i.ApplyReceipt(500.01m)); });
Check("invoice receipt on draft rejected", () => Throws<DomainException>(() => new Invoice { Amount = 5m }.ApplyReceipt(1m)));

// ---------- Posting rules ----------
Check("bill approval posting", () => { var b = NewBill(1250m); var e = PostingRules.ForBillApproval(b, expense, ap);
    return e.Lines.Single(l => l.AccountId == expense).Debit == 1250m && e.Lines.Single(l => l.AccountId == ap).Credit == 1250m
        && e.Source == JournalSource.Bill && e.SourceId == b.Id && e.Date == b.IssueDate && e.TotalDebit == e.TotalCredit; });
Check("bill payment posting", () => { var b = NewBill(); var p = new Payment { PaymentDate = today, Amount = 500m }; var e = PostingRules.ForBillPayment(b, p, ap, cash);
    return e.Lines.Single(l => l.AccountId == ap).Debit == 500m && e.Lines.Single(l => l.AccountId == cash).Credit == 500m && e.Source == JournalSource.BillPayment; });
Check("invoice approval posting", () => { var i = new Invoice { Number = "I", Amount = 4000m, IssueDate = today }; var e = PostingRules.ForInvoiceApproval(i, ar, revenue);
    return e.Lines.Single(l => l.AccountId == ar).Debit == 4000m && e.Lines.Single(l => l.AccountId == revenue).Credit == 4000m && e.Source == JournalSource.Invoice; });
Check("receipt posting", () => { var i = new Invoice { Number = "I" }; var r = new Receipt { ReceiptDate = today, Amount = 1500m }; var e = PostingRules.ForReceipt(i, r, ar, cash);
    return e.Lines.Single(l => l.AccountId == cash).Debit == 1500m && e.Lines.Single(l => l.AccountId == ar).Credit == 1500m && e.TotalDebit == e.TotalCredit; });
Check("AP control account nets to outstanding", () =>
{   // bill 1000 approved, 300 paid -> AP credit balance must equal the outstanding 700
    var b = NewBill(1000m); b.Approve(); b.ApplyPayment(300m);
    var approval = PostingRules.ForBillApproval(b, expense, ap);
    var payment = PostingRules.ForBillPayment(b, new Payment { PaymentDate = today, Amount = 300m }, ap, cash);
    var apBalance = new[] { approval, payment }.SelectMany(e => e.Lines).Where(l => l.AccountId == ap).Sum(l => l.Credit - l.Debit);
    return apBalance == b.Outstanding;
});

// ---------- Aging ----------
foreach (var (days, expected) in new[] { (-10, AgingBucket.Days0To30), (0, AgingBucket.Days0To30), (1, AgingBucket.Days0To30), (30, AgingBucket.Days0To30),
    (31, AgingBucket.Days31To60), (60, AgingBucket.Days31To60), (61, AgingBucket.Days61To90), (90, AgingBucket.Days61To90), (91, AgingBucket.Over90), (365, AgingBucket.Over90) })
    Check($"bucket {days} days past due", () => AgingCalculator.GetBucket(today.AddDays(-days), today) == expected);
Check("bucket ignores time of day", () => AgingCalculator.GetBucket(today.AddDays(-30).AddHours(23), today.AddHours(1)) == AgingBucket.Days0To30);
var p1 = Guid.NewGuid(); var p2 = Guid.NewGuid();
Check("aging buckets per party", () =>
{
    var r = AgingReportBuilder.Build(new[]
    {
        new AgingItem(p1, "Alpha", today.AddDays(-10), 100m), new AgingItem(p1, "Alpha", today.AddDays(-45), 200m),
        new AgingItem(p1, "Alpha", today.AddDays(-75), 300m), new AgingItem(p1, "Alpha", today.AddDays(-120), 400m),
        new AgingItem(p1, "Alpha", today.AddDays(-5), 0m)
    }, today);
    var row = r.Rows.Single();
    return row.Days0To30 == 100m && row.Days31To60 == 200m && row.Days61To90 == 300m && row.Over90 == 400m && row.Total == 1000m;
});
Check("aging sums same bucket", () => AgingReportBuilder.Build(new[] { new AgingItem(p1, "A", today.AddDays(-5), 100m), new AgingItem(p1, "A", today.AddDays(-20), 50.25m) }, today).Rows.Single().Days0To30 == 150.25m);
Check("aging not-yet-due in first bucket", () => AgingReportBuilder.Build(new[] { new AgingItem(p1, "A", today.AddDays(20), 80m) }, today).Rows.Single().Days0To30 == 80m);
Check("aging rows ordered by name", () => AgingReportBuilder.Build(new[] { new AgingItem(p2, "Zulu", today, 1m), new AgingItem(p1, "Alpha", today, 1m) }, today).Rows.Select(r => r.PartyName).SequenceEqual(new[] { "Alpha", "Zulu" }));
Check("aging totals row", () =>
{
    var t = AgingReportBuilder.Build(new[]
    {
        new AgingItem(p1, "A", today.AddDays(-10), 100m), new AgingItem(p2, "Z", today.AddDays(-10), 25m), new AgingItem(p1, "A", today.AddDays(-50), 200m),
        new AgingItem(p2, "Z", today.AddDays(-70), 300m), new AgingItem(p2, "Z", today.AddDays(-200), 400m)
    }, today).Totals;
    return t.Days0To30 == 125m && t.Days31To60 == 200m && t.Days61To90 == 300m && t.Over90 == 400m && t.Total == 1025m;
});
Check("aging excludes zero outstanding", () => AgingReportBuilder.Build(new[] { new AgingItem(p1, "A", today.AddDays(-100), 0m), new AgingItem(p2, "Z", today, 10m) }, today).Rows.Single().PartyName == "Z");
Check("aging empty", () => { var r = AgingReportBuilder.Build(Array.Empty<AgingItem>(), today); return r.Rows.Count == 0 && r.Totals.Total == 0 && r.AsOf == today; });
Check("aging as-of shifts buckets", () =>
{
    var items = new[] { new AgingItem(p1, "A", today, 100m) };
    return AgingReportBuilder.Build(items, today).Rows.Single().Days0To30 == 100m
        && AgingReportBuilder.Build(items, today.AddDays(45)).Rows.Single().Days31To60 == 100m
        && AgingReportBuilder.Build(items, today.AddDays(120)).Rows.Single().Over90 == 100m;
});

// ---------- Paging ----------
Check("page clamps", () => { var q = new PageQuery { Page = -3, PageSize = 5000 }; return q.Page == 1 && q.PageSize == 100 && new PageQuery { PageSize = 0 }.PageSize == 1; });
Check("page defaults", () => new PageQuery().Page == 1 && new PageQuery().PageSize == 20);
Check("total pages + map", () => { var p = new PagedResult<int> { Items = new[] { 1, 2 }, Page = 1, PageSize = 2, TotalCount = 5 }; return p.TotalPages == 3 && p.Map(x => x * 2).Items.SequenceEqual(new[] { 2, 4 }); });

Console.WriteLine($"MiniERP.CoreChecks: {pass} passed, {fail} failed");
return fail == 0 ? 0 : 1;
