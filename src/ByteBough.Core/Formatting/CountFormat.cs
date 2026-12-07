using System.Globalization;

namespace ByteBough.Core.Formatting;

/// <summary>File and folder counts: "4,120 files", "38K files", "1.2M files".</summary>
public static class CountFormat
{
    /// <summary>Short form for lists: full number under 10,000, then whole thousands, then millions.</summary>
    public static string Compact(long count)
    {
        if (count < 10_000)
        {
            return Full(count);
        }

        double thousands = Math.Round(count / 1_000.0, MidpointRounding.AwayFromZero);
        if (thousands < 1_000)
        {
            return thousands.ToString("0", CultureInfo.InvariantCulture) + "K";
        }

        return (count / 1_000_000.0).ToString("0.0", CultureInfo.InvariantCulture) + "M";
    }

    /// <summary>Every digit, with thousands separators: "812,440".</summary>
    public static string Full(long count) => count.ToString("#,0", CultureInfo.InvariantCulture);
}
