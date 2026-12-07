using System.Globalization;

namespace ByteBough.Core.Formatting;

public static class RelativeDate
{
    /// <summary>"Today", "Yesterday", "2 days ago", "Last week", then "Nov 8" this year or "Nov 8, 2025" before.</summary>
    public static string Describe(DateTime whenLocal, DateTime nowLocal)
    {
        var days = (nowLocal.Date - whenLocal.Date).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 7 => $"{days} days ago",
            < 14 => "Last week",
            _ when whenLocal.Year == nowLocal.Year => whenLocal.ToString("MMM d", CultureInfo.InvariantCulture),
            _ => whenLocal.ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
        };
    }
}
