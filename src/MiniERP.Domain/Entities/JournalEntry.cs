using MiniERP.Domain.Common;
using MiniERP.Domain.Enums;
using MiniERP.Domain.Exceptions;

namespace MiniERP.Domain.Entities;

public readonly record struct JournalLineInput(Guid AccountId, decimal Debit, decimal Credit, string? Memo = null);

/// <summary>
/// A double-entry journal entry. It can only be created through <see cref="Create"/>,
/// which guarantees total debits equal total credits.
/// </summary>
public class JournalEntry : BaseEntity
{
    private readonly List<JournalLine> _lines = new();

    private JournalEntry() { }

    public string EntryNumber { get; private set; } = "";
    public DateTime Date { get; private set; }
    public string Description { get; private set; } = "";
    public JournalSource Source { get; private set; }
    public Guid? SourceId { get; private set; }
    public IReadOnlyCollection<JournalLine> Lines => _lines;

    public decimal TotalDebit => _lines.Sum(l => l.Debit);
    public decimal TotalCredit => _lines.Sum(l => l.Credit);

    public static JournalEntry Create(
        DateTime date,
        string description,
        IEnumerable<JournalLineInput> lines,
        JournalSource source = JournalSource.Manual,
        Guid? sourceId = null)
    {
        if (string.IsNullOrWhiteSpace(description))
            throw new DomainException("A journal entry needs a description.");

        var input = lines?.ToList() ?? new List<JournalLineInput>();
        if (input.Count < 2)
            throw new DomainException("A journal entry needs at least two lines.");

        var entry = new JournalEntry
        {
            Date = date.Date,
            Description = description.Trim(),
            Source = source,
            SourceId = sourceId
        };
        entry.EntryNumber = $"JE-{entry.Date:yyyyMMdd}-{entry.Id.ToString("N")[..6].ToUpperInvariant()}";

        foreach (var l in input)
        {
            if (l.Debit < 0 || l.Credit < 0)
                throw new DomainException("Debit and credit amounts cannot be negative.");
            if (l.Debit > 0 && l.Credit > 0)
                throw new DomainException("A line cannot have both a debit and a credit.");
            if (l.Debit == 0 && l.Credit == 0)
                throw new DomainException("A line must have a debit or a credit amount.");
            if (decimal.Round(l.Debit, 2) != l.Debit || decimal.Round(l.Credit, 2) != l.Credit)
                throw new DomainException("Amounts support at most two decimal places.");

            entry._lines.Add(new JournalLine(entry.Id, l.AccountId, l.Debit, l.Credit, l.Memo));
        }

        var totalDebit = entry._lines.Sum(l => l.Debit);
        var totalCredit = entry._lines.Sum(l => l.Credit);
        if (totalDebit != totalCredit)
            throw new UnbalancedJournalEntryException(totalDebit, totalCredit);

        return entry;
    }
}

public class JournalLine : BaseEntity
{
    private JournalLine() { }

    internal JournalLine(Guid journalEntryId, Guid accountId, decimal debit, decimal credit, string? memo)
    {
        JournalEntryId = journalEntryId;
        AccountId = accountId;
        Debit = debit;
        Credit = credit;
        Memo = memo;
    }

    public Guid JournalEntryId { get; private set; }
    public JournalEntry JournalEntry { get; private set; } = null!;
    public Guid AccountId { get; private set; }
    public Account Account { get; private set; } = null!;
    public decimal Debit { get; private set; }
    public decimal Credit { get; private set; }
    public string? Memo { get; private set; }
}
