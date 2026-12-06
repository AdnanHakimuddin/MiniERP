using MiniERP.Application.Dtos;
using MiniERP.Domain.Accounting;
using MiniERP.Domain.Enums;

namespace MiniERP.Application.Reports;

public readonly record struct AgingItem(Guid PartyId, string PartyName, DateTime DueDate, decimal Outstanding);

public static class AgingReportBuilder
{
    /// <summary>Builds the 0-30 / 31-60 / 61-90 / 90+ report, one row per party plus a totals row.</summary>
    public static AgingReportDto Build(IEnumerable<AgingItem> items, DateTime asOf)
    {
        var report = new AgingReportDto { AsOf = asOf.Date };

        foreach (var group in items.Where(i => i.Outstanding > 0).GroupBy(i => i.PartyId))
        {
            var row = new AgingRowDto { PartyId = group.Key, PartyName = group.First().PartyName };
            foreach (var item in group) Add(row, AgingCalculator.GetBucket(item.DueDate, asOf), item.Outstanding);
            report.Rows.Add(row);
        }

        report.Rows = report.Rows.OrderBy(r => r.PartyName).ToList();
        foreach (var r in report.Rows)
        {
            report.Totals.Days0To30 += r.Days0To30;
            report.Totals.Days31To60 += r.Days31To60;
            report.Totals.Days61To90 += r.Days61To90;
            report.Totals.Over90 += r.Over90;
        }
        return report;
    }

    private static void Add(AgingRowDto row, AgingBucket bucket, decimal amount)
    {
        switch (bucket)
        {
            case AgingBucket.Days0To30: row.Days0To30 += amount; break;
            case AgingBucket.Days31To60: row.Days31To60 += amount; break;
            case AgingBucket.Days61To90: row.Days61To90 += amount; break;
            default: row.Over90 += amount; break;
        }
    }
}
