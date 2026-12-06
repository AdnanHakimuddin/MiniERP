using MiniERP.Domain.Enums;

namespace MiniERP.Domain.Accounting;

public static class AgingCalculator
{
    /// <summary>
    /// Buckets by days past the due date: 0-30, 31-60, 61-90, 90+.
    /// Items that are not yet due are placed in the first bucket (0-30).
    /// </summary>
    public static AgingBucket GetBucket(DateTime dueDate, DateTime asOf)
    {
        var days = (asOf.Date - dueDate.Date).Days;
        if (days <= 30) return AgingBucket.Days0To30;
        if (days <= 60) return AgingBucket.Days31To60;
        if (days <= 90) return AgingBucket.Days61To90;
        return AgingBucket.Over90;
    }
}
