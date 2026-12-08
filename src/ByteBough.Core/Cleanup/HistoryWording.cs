using System.Globalization;

namespace ByteBough.Core.Cleanup;

/// <summary>The History page's words (design 7).</summary>
public static class HistoryWording
{
    public const string Empty = "No clean-ups yet. When you clean something up, it's listed here with where it went.";

    /// <summary>"Today, 1:18 AM", "Yesterday, 9:05 PM", "Nov 28" this year, "Nov 28, 2025" before.</summary>
    public static string When(DateTime whenLocal, DateTime nowLocal)
    {
        var culture = CultureInfo.InvariantCulture;
        if (whenLocal.Date == nowLocal.Date)
        {
            return "Today, " + whenLocal.ToString("h:mm tt", culture);
        }

        if (whenLocal.Date == nowLocal.Date.AddDays(-1))
        {
            return "Yesterday, " + whenLocal.ToString("h:mm tt", culture);
        }

        return whenLocal.ToString(whenLocal.Year == nowLocal.Year ? "MMM d" : "MMM d, yyyy", culture);
    }
}
