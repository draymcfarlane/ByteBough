using System.Globalization;

namespace ByteBough.Core.Formatting;

/// <summary>How long a scan has run, like a clock: "0:07", "12:00", "1:02:03".</summary>
public static class ElapsedTime
{
    public static string Format(TimeSpan elapsed)
    {
        var whole = TimeSpan.FromSeconds(Math.Floor(Math.Max(0, elapsed.TotalSeconds)));
        return whole.TotalHours >= 1
            ? whole.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : whole.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}
